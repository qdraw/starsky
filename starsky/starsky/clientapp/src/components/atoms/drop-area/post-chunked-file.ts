import { IConnectionDefault } from "../../../interfaces/IConnectionDefault";
import FetchPost from "../../../shared/fetch/fetch-post";
import { Sha256 } from "../../../shared/hash/sha256";

/**
 * Chunk size in bytes. Proxies such as Cloudflare accept 100 MB per request,
 * so stay well below it (the server accepts at most 100_000_000 bytes per chunk)
 */
export const ChunkSizeBytes = 50 * 1024 * 1024;

/**
 * Files bigger than this are uploaded in multiple requests
 */
export const ChunkThresholdBytes = ChunkSizeBytes;

/**
 * Same limit as the server (ChunkedUploadHelper.MaxTotalBytes), 20 GB
 */
export const MaxFileSizeBytes = 20 * 1024 * 1024 * 1024;

const MaxAttempts = 3;

/**
 * A whole upload is restarted once when the server cannot assemble the file
 */
const MaxUploadRuns = 2;

/**
 * The server derives the name from this header; non-latin1 characters would make fetch throw,
 * so send the UTF-8 bytes base64 encoded (the server decodes and slugifies the name, so
 * 'fotó' becomes 'foto' just like on the normal upload)
 */
export function EncodeFileNameHeader(name: string): string {
  try {
    // percent-encoding is UTF-8; turn every %XX back into one byte (as a latin1 char) for btoa
    return btoa(
      encodeURIComponent(name).replaceAll(/%([\dA-F]{2})/g, (_, hex: string) =>
        String.fromCodePoint(Number.parseInt(hex, 16))
      )
    );
  } catch {
    // lone surrogates cannot be encoded
    // eslint-disable-next-line no-control-regex
    return btoa(name.replaceAll(/[^\x20-\x7E]/g, "_"));
  }
}

/**
 * Blob.arrayBuffer is not available in every environment (e.g. older jsdom)
 */
function readBytes(blob: Blob): Promise<Uint8Array> {
  if (typeof blob.arrayBuffer === "function") {
    return blob.arrayBuffer().then((buffer) => new Uint8Array(buffer));
  }
  return new Promise((resolve, reject) => {
    const reader = new FileReader();
    reader.onload = () => resolve(new Uint8Array(reader.result as ArrayBuffer));
    reader.onerror = () => reject(reader.error ?? new Error("read failed"));
    reader.readAsArrayBuffer(blob); // NOSONAR: fallback for environments without Blob.arrayBuffer
  });
}

function delay(ms: number): Promise<void> {
  return new Promise((resolve) => setTimeout(resolve, ms));
}

/**
 * Network errors (999) and server errors can be temporary, other errors will not change on retry
 */
function isRetryable(response: IConnectionDefault): boolean {
  return response.statusCode === 999 || response.statusCode >= 500;
}

/**
 * Upload one file in multiple requests to `${endpoint}/chunk`.
 * The server answers 202 until the last chunk is in; the answer of the last chunk is
 * the same as the answer of the normal endpoint.
 * @param endpoint the normal endpoint, e.g. /api/upload
 * @param folderPath the 'to' header (optional for import)
 * @param file the file to upload
 * @param onProgress called before each chunk (1-based)
 * @param retryDelayMs wait between retries, increases per attempt
 * @param chunkSize bytes per request (default ChunkSizeBytes)
 * @returns the response of the last chunk, or the first failed response
 */
export async function PostChunkedFile(
  endpoint: string,
  folderPath: string | undefined,
  file: File,
  onProgress?: (chunk: number, total: number) => void,
  retryDelayMs = 1000,
  chunkSize = ChunkSizeBytes
): Promise<IConnectionDefault> {
  let response: IConnectionDefault = { statusCode: 999, data: null };
  for (let run = 1; run <= MaxUploadRuns; run++) {
    const result = await PostChunksOnce(
      endpoint,
      folderPath,
      file,
      onProgress,
      retryDelayMs,
      chunkSize
    );
    response = result.response;
    if (!result.restart) {
      return response;
    }
  }
  return response;
}

/**
 * One run over all chunks with a new upload id
 * @returns restart: true when a new run (new upload id) can fix the problem:
 * - 422 on the last chunk: the merged file did not match size/checksum (bytes changed in transit)
 * - 202 on the last chunk: the earlier answer of this chunk was lost, so the server already
 *   merged (and imported) it and the retry found an empty chunk folder. A new run is
 *   safe: the import detects the duplicate.
 */
async function PostChunksOnce(
  endpoint: string,
  folderPath: string | undefined,
  file: File,
  onProgress: ((chunk: number, total: number) => void) | undefined,
  retryDelayMs: number,
  chunkSize: number
): Promise<{ response: IConnectionDefault; restart: boolean }> {
  const total = Math.max(1, Math.ceil(file.size / chunkSize));
  // hashed while uploading, so the file is read once and never fully in memory
  const hash = new Sha256();
  const uploadId = crypto.randomUUID();
  let response: IConnectionDefault = { statusCode: 999, data: null };

  for (let index = 0; index < total; index++) {
    onProgress?.(index + 1, total);
    const body = file.slice(index * chunkSize, (index + 1) * chunkSize);
    hash.update(await readBytes(body));
    // the server verifies when the last chunk arrives
    const checksum = index === total - 1 ? { "file-sha256": hash.digestHex() } : {};

    for (let attempt = 1; attempt <= MaxAttempts; attempt++) {
      response = await FetchPost(`${endpoint}/chunk`, body, "post", {
        "Content-Type": "application/octet-stream",
        to: folderPath,
        "upload-id": uploadId,
        "chunk-index": String(index),
        "chunk-total": String(total),
        "file-size": String(file.size),
        filename: EncodeFileNameHeader(file.name),
        ...checksum
      });

      // 202 is the answer of a stored chunk, the last chunk has the result of the import
      if (response.statusCode < 400 || !isRetryable(response) || attempt === MaxAttempts) {
        break;
      }
      await delay(retryDelayMs * attempt);
    }

    const isLast = index === total - 1;
    if (response.statusCode >= 400) {
      return { response, restart: isLast && response.statusCode === 422 };
    }
    if (isLast && response.statusCode === 202) {
      return { response, restart: true };
    }
  }

  return { response, restart: false };
}

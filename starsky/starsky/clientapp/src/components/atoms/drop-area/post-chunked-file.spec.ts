import { IExifStatus } from "../../../interfaces/IExifStatus";
import * as FetchPost from "../../../shared/fetch/fetch-post";
import {
  ChunkSizeBytes,
  EncodeFileNameHeader,
  PostChunkedFile,
  ChunkThresholdBytes
} from "./post-chunked-file";
import { createHash } from "node:crypto";
import { PostSingleFormData } from "./post-single-form-data";

/**
 * A File of a given size without allocating that memory
 */
function fakeFile(size: number, name = "big photo.jpg"): File {
  return {
    name,
    size,
    type: "image/jpeg",
    // the content is not important here, a tiny buffer keeps the hashing fast
    slice: jest.fn((start: number, end: number) => ({
      size: Math.min(end, size) - start,
      arrayBuffer: () => Promise.resolve(new ArrayBuffer(1))
    })) as unknown as File["slice"]
  } as unknown as File;
}

describe("EncodeFileNameHeader", () => {
  it("is base64 of ascii", () => {
    expect(atob(EncodeFileNameHeader("a b.jpg"))).toBe("a b.jpg");
  });

  it("keeps non latin1 characters as utf-8 bytes, the header itself stays ascii", () => {
    const encoded = EncodeFileNameHeader("é日本.jpg");
    expect(encoded).toMatch(/^[A-Za-z0-9+/=]+$/);
    const percent = Array.from(
      atob(encoded),
      (c) => "%" + (c.codePointAt(0) ?? 0).toString(16).padStart(2, "0")
    ).join("");
    expect(decodeURIComponent(percent)).toBe("é日本.jpg");
  });
});

describe("EncodeFileNameHeader lone surrogate", () => {
  it("falls back to ascii with underscores", () => {
    expect(atob(EncodeFileNameHeader("a\uD800b.jpg"))).toBe("a_b.jpg");
  });
});

describe("PostChunkedFile", () => {
  afterEach(() => {
    jest.restoreAllMocks();
  });

  it("sends all parts in order with the headers and returns the last answer", async () => {
    const lastAnswer = { statusCode: 200, data: [{ status: IExifStatus.Ok }] };
    const spy = jest
      .spyOn(FetchPost, "default")
      .mockResolvedValueOnce({ statusCode: 202, data: {} })
      .mockResolvedValueOnce({ statusCode: 202, data: {} })
      .mockResolvedValueOnce(lastAnswer);
    const progress = jest.fn();

    const size = ChunkSizeBytes * 2 + 10;
    const result = await PostChunkedFile("/api/upload", "/folder", fakeFile(size), progress, 0);

    expect(result).toBe(lastAnswer);
    expect(spy).toHaveBeenCalledTimes(3);
    expect(progress.mock.calls).toEqual([
      [1, 3],
      [2, 3],
      [3, 3]
    ]);
    const [url, body, method, headers] = spy.mock.calls[2];
    expect(url).toBe("/api/upload/chunk");
    expect((body as Blob).size).toBe(10);
    expect(method).toBe("post");
    expect(headers).toMatchObject({
      to: "/folder",
      "chunk-index": "2",
      "chunk-total": "3",
      "file-size": String(size),
      "Content-Type": "application/octet-stream"
    });
    // same id for every part
    const ids = new Set(spy.mock.calls.map((c) => (c[3] as Record<string, string>)["upload-id"]));
    expect(ids.size).toBe(1);
  });

  it("sends the sha256 of the whole file on the last part only", async () => {
    const spy = jest
      .spyOn(FetchPost, "default")
      .mockResolvedValueOnce({ statusCode: 202, data: {} })
      .mockResolvedValueOnce({ statusCode: 202, data: {} })
      .mockResolvedValueOnce({ statusCode: 200, data: [] });
    const content = Uint8Array.from({ length: 25 }, (_, i) => i * 7);
    const file = new File([content], "a.jpg");

    // 10 byte parts: 10 + 10 + 5
    await PostChunkedFile("/api/upload", "/", file, undefined, 0, 10);

    const headers = spy.mock.calls.map((call) => call[3] as Record<string, string>);
    expect(headers[0]["file-sha256"]).toBeUndefined();
    expect(headers[1]["file-sha256"]).toBeUndefined();
    expect(headers[2]["file-sha256"]).toBe(createHash("sha256").update(content).digest("hex"));
  });

  it("hashes a part once, also when it is retried", async () => {
    const spy = jest
      .spyOn(FetchPost, "default")
      .mockResolvedValueOnce({ statusCode: 999, data: null })
      .mockResolvedValueOnce({ statusCode: 200, data: [] });
    const content = Uint8Array.from({ length: 5 }, (_, i) => i + 1);

    await PostChunkedFile("/api/upload", "/", new File([content], "a.jpg"), undefined, 0, 10);

    const hash = createHash("sha256").update(content).digest("hex");
    expect((spy.mock.calls[0][3] as Record<string, string>)["file-sha256"]).toBe(hash);
    expect((spy.mock.calls[1][3] as Record<string, string>)["file-sha256"]).toBe(hash);
  });

  it("retries a temporary failure and continues", async () => {
    const spy = jest
      .spyOn(FetchPost, "default")
      .mockResolvedValueOnce({ statusCode: 999, data: null })
      .mockResolvedValueOnce({ statusCode: 202, data: {} })
      .mockResolvedValueOnce({ statusCode: 200, data: [] });

    const result = await PostChunkedFile(
      "/api/import",
      undefined,
      fakeFile(ChunkSizeBytes + 1),
      undefined,
      0
    );

    expect(spy).toHaveBeenCalledTimes(3);
    expect(result.statusCode).toBe(200);
  });

  it("gives up after three attempts", async () => {
    const spy = jest.spyOn(FetchPost, "default").mockResolvedValue({ statusCode: 999, data: null });

    const result = await PostChunkedFile(
      "/api/import",
      undefined,
      fakeFile(ChunkSizeBytes + 1),
      undefined,
      0
    );

    expect(spy).toHaveBeenCalledTimes(3);
    expect(result.statusCode).toBe(999);
  });

  it("does not retry a client error and stops", async () => {
    const spy = jest.spyOn(FetchPost, "default").mockResolvedValue({ statusCode: 422, data: null });

    const result = await PostChunkedFile(
      "/api/import",
      undefined,
      fakeFile(ChunkSizeBytes * 3),
      undefined,
      0
    );

    expect(spy).toHaveBeenCalledTimes(1);
    expect(result.statusCode).toBe(422);
  });

  it("restarts with a new upload id when the answer of the last part was lost", async () => {
    // the server merged and imported on the first try, but the answer never arrived;
    // the retry of the last part finds an empty chunk folder and answers 202
    // jest.setup fixes randomUUID, so give each run its own id
    jest
      .spyOn(crypto, "randomUUID")
      .mockReturnValueOnce("11111111-1111-4111-8111-111111111111")
      .mockReturnValueOnce("22222222-2222-4222-8222-222222222222");
    const lastAnswer = { statusCode: 200, data: [{ status: IExifStatus.Ok }] };
    const spy = jest
      .spyOn(FetchPost, "default")
      .mockResolvedValueOnce({ statusCode: 202, data: {} })
      .mockResolvedValueOnce({ statusCode: 999, data: null })
      .mockResolvedValueOnce({ statusCode: 202, data: {} })
      // second run
      .mockResolvedValueOnce({ statusCode: 202, data: {} })
      .mockResolvedValueOnce(lastAnswer);

    const result = await PostChunkedFile(
      "/api/upload",
      "/folder",
      fakeFile(ChunkSizeBytes + 1),
      undefined,
      0
    );

    expect(result).toBe(lastAnswer);
    expect(spy).toHaveBeenCalledTimes(5);
    const firstId = (spy.mock.calls[0][3] as Record<string, string>)["upload-id"];
    const secondId = (spy.mock.calls[3][3] as Record<string, string>)["upload-id"];
    expect(secondId).not.toBe(firstId);
  });

  it("restarts once when the merged file is corrupt (bytes changed in transit)", async () => {
    const lastAnswer = { statusCode: 200, data: [{ status: IExifStatus.Ok }] };
    const spy = jest
      .spyOn(FetchPost, "default")
      .mockResolvedValueOnce({ statusCode: 202, data: {} })
      .mockResolvedValueOnce({ statusCode: 422, data: "checksum does not match" })
      .mockResolvedValueOnce({ statusCode: 202, data: {} })
      .mockResolvedValueOnce(lastAnswer);

    const result = await PostChunkedFile(
      "/api/upload",
      "/folder",
      fakeFile(ChunkSizeBytes + 1),
      undefined,
      0
    );

    expect(result).toBe(lastAnswer);
    expect(spy).toHaveBeenCalledTimes(4);
  });

  it("does not restart forever when the merged file stays corrupt", async () => {
    const spy = jest
      .spyOn(FetchPost, "default")
      .mockResolvedValueOnce({ statusCode: 202, data: {} })
      .mockResolvedValue({ statusCode: 422, data: "checksum does not match" });

    const result = await PostChunkedFile(
      "/api/upload",
      "/folder",
      fakeFile(ChunkSizeBytes + 1),
      undefined,
      0
    );

    // mockResolvedValue keeps answering 422 for every part, so the second run stops at once
    expect(result.statusCode).toBe(422);
    expect(spy.mock.calls.length).toBeLessThanOrEqual(4);
  });
});

describe("PostSingleFormData chunk switch", () => {
  afterEach(() => {
    jest.restoreAllMocks();
  });

  it("uses the chunk endpoint above the threshold", (done) => {
    const spy = jest
      .spyOn(FetchPost, "default")
      .mockResolvedValueOnce({ statusCode: 202, data: {} })
      .mockResolvedValueOnce({
        statusCode: 200,
        data: [{ status: IExifStatus.Ok, fileIndexItem: { filePath: "/a.jpg" } }]
      });
    const file = fakeFile(ChunkThresholdBytes + 1, "a.jpg");

    PostSingleFormData(
      "/api/upload",
      "/",
      [file],
      0,
      [],
      (result) => {
        expect(spy.mock.calls[0][0]).toBe("/api/upload/chunk");
        expect(result).toHaveLength(1);
        expect(result[0].filePath).toBe("/a.jpg");
        done();
      },
      jest.fn()
    );
  });

  it("uses the normal endpoint at the threshold", (done) => {
    const spy = jest.spyOn(FetchPost, "default").mockResolvedValueOnce({
      statusCode: 200,
      data: [{ status: IExifStatus.Ok, fileIndexItem: { filePath: "/a.jpg" } }]
    });
    const file = new File(["x"], "a.jpg");
    Object.defineProperty(file, "size", { value: ChunkThresholdBytes });

    PostSingleFormData(
      "/api/upload",
      "/",
      [file],
      0,
      [],
      () => {
        expect(spy.mock.calls[0][0]).toBe("/api/upload");
        expect(spy.mock.calls[0][1]).toBeInstanceOf(FormData);
        done();
      },
      jest.fn()
    );
  });

  it("reports a server error when the answer is not a list", (done) => {
    jest
      .spyOn(FetchPost, "default")
      .mockResolvedValueOnce({ statusCode: 404, data: { status: "x" } });
    const file = new File(["x"], "a.jpg");

    PostSingleFormData(
      "/api/upload",
      "/missing",
      [file],
      0,
      [],
      (result) => {
        expect(result[0].status).toBe(IExifStatus.ServerError);
        done();
      },
      jest.fn()
    );
  });
});

describe("PostChunkedFile restarts", () => {
  afterEach(() => {
    jest.restoreAllMocks();
  });

  it("gives up and returns the last answer when every run needs a restart", async () => {
    const spy = jest.spyOn(FetchPost, "default").mockResolvedValue({ statusCode: 202, data: {} });

    const result = await PostChunkedFile("/api/upload", "/folder", fakeFile(10), undefined, 0);

    expect(result.statusCode).toBe(202);
    expect(spy.mock.calls.length).toBeGreaterThan(1);
  });
});

describe("PostChunkedFile without Blob.arrayBuffer", () => {
  afterEach(() => {
    jest.restoreAllMocks();
  });

  function blobWithoutArrayBuffer(): File {
    const blob = new Blob([new Uint8Array([1, 2, 3])]);
    Object.defineProperty(blob, "arrayBuffer", { value: undefined });
    return {
      name: "a.jpg",
      size: 3,
      type: "image/jpeg",
      slice: () => blob
    } as unknown as File;
  }

  it("reads the chunk with FileReader", async () => {
    const spy = jest
      .spyOn(FetchPost, "default")
      .mockResolvedValueOnce({ statusCode: 200, data: [] });

    const result = await PostChunkedFile(
      "/api/upload",
      "/folder",
      blobWithoutArrayBuffer(),
      undefined,
      0
    );

    expect(result.statusCode).toBe(200);
    expect(spy).toHaveBeenCalledTimes(1);
  });

  it("rejects when FileReader fails", async () => {
    jest.spyOn(FileReader.prototype, "readAsArrayBuffer").mockImplementation(function (
      this: FileReader
    ) {
      setTimeout(() => this.onerror?.(new ProgressEvent("error") as ProgressEvent<FileReader>));
    });

    await expect(
      PostChunkedFile("/api/upload", "/folder", blobWithoutArrayBuffer(), undefined, 0)
    ).rejects.toThrow("read failed");
  });
});

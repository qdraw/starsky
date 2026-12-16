/**
 * Scale a picture down in the browser so it stays small enough for the server (the picture of a
 * tenant is kept in the database). The result is a png or webp: the server checks the content
 * and does not accept anything else
 * @param file picture chosen by the user
 * @param maxSize longest side in pixels
 * @param maxBytes largest result, null when the picture does not fit
 */
export const ScaleImageToBlob = async (
  file: Blob,
  maxSize = 128,
  maxBytes = 60 * 1024
): Promise<Blob | null> => {
  let bitmap: ImageBitmap;
  try {
    bitmap = await createImageBitmap(file);
  } catch {
    // not a picture
    return null;
  }

  const scale = Math.min(1, maxSize / Math.max(bitmap.width, bitmap.height));
  const canvas = document.createElement("canvas");
  canvas.width = Math.max(1, Math.round(bitmap.width * scale));
  canvas.height = Math.max(1, Math.round(bitmap.height * scale));
  canvas.getContext("2d")?.drawImage(bitmap, 0, 0, canvas.width, canvas.height);
  bitmap.close();

  for (const type of ["image/png", "image/webp"]) {
    const blob = await new Promise<Blob | null>((resolve) => canvas.toBlob(resolve, type, 0.9));
    // a browser that can not make the type falls back to png
    if (blob && blob.type === type && blob.size <= maxBytes) return blob;
  }
  return null;
};

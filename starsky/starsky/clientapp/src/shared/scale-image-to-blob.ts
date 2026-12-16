const ToBlob = (canvas: HTMLCanvasElement, type: string, quality: number) =>
  new Promise<Blob | null>((resolve) => canvas.toBlob(resolve, type, quality));

const Draw = (bitmap: ImageBitmap, size: number, background?: string): HTMLCanvasElement => {
  const scale = Math.min(1, size / Math.max(bitmap.width, bitmap.height));
  const canvas = document.createElement("canvas");
  canvas.width = Math.max(1, Math.round(bitmap.width * scale));
  canvas.height = Math.max(1, Math.round(bitmap.height * scale));
  const context = canvas.getContext("2d");
  if (background && context) {
    // jpeg has no transparency: it would turn black
    context.fillStyle = background;
    context.fillRect(0, 0, canvas.width, canvas.height);
  }
  context?.drawImage(bitmap, 0, 0, canvas.width, canvas.height);
  return canvas;
};

/**
 * Scale a picture down in the browser so it stays small enough for the server (the picture of a
 * tenant is kept in the database). The result is a png, webp or jpeg: the server checks the
 * content and does not accept anything else. A photo does not fit as png at full size, so
 * lossy types and smaller sizes are tried until it fits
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

  try {
    for (const size of [maxSize, Math.round(maxSize / 2), Math.round(maxSize / 4)]) {
      const canvas = Draw(bitmap, size);
      // png first: lossless, and keeps transparency
      const png = await ToBlob(canvas, "image/png", 0.9);
      if (png && png.type === "image/png" && png.size <= maxBytes) return png;

      // a browser that can not make the type falls back to png, which is skipped here
      const webp = await ToBlob(canvas, "image/webp", 0.9);
      if (webp && webp.type === "image/webp" && webp.size <= maxBytes) return webp;

      const jpegCanvas = Draw(bitmap, size, "#ffffff");
      for (const quality of [0.9, 0.7, 0.5]) {
        const jpeg = await ToBlob(jpegCanvas, "image/jpeg", quality);
        if (jpeg && jpeg.type === "image/jpeg" && jpeg.size <= maxBytes) return jpeg;
      }
    }
    return null;
  } finally {
    bitmap.close();
  }
};

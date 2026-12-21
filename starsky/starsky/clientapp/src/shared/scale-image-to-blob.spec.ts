import { ScaleImageToBlob } from "./scale-image-to-blob";

describe("ScaleImageToBlob", () => {
  afterEach(() => jest.restoreAllMocks());

  const mockCanvas = (blobs: (Blob | null)[]) => {
    const toBlob = jest.fn((callback: BlobCallback) => callback(blobs.shift() ?? null));
    jest.spyOn(document, "createElement").mockReturnValue({
      getContext: () => ({ drawImage: jest.fn(), fillRect: jest.fn() }),
      toBlob
    } as unknown as HTMLCanvasElement);
    return toBlob;
  };

  const mockBitmap = (width: number, height: number) => {
    const close = jest.fn();
    (globalThis as unknown as { createImageBitmap: unknown }).createImageBitmap = jest
      .fn()
      .mockResolvedValue({ width, height, close });
    return close;
  };

  afterAll(() => {
    delete (globalThis as unknown as { createImageBitmap?: unknown }).createImageBitmap;
  });

  it("returns null for something that is not a picture", async () => {
    (globalThis as unknown as { createImageBitmap: unknown }).createImageBitmap = jest
      .fn()
      .mockRejectedValue(new Error("no picture"));
    expect(await ScaleImageToBlob(new Blob(["x"]))).toBeNull();
  });

  it("returns a png that fits", async () => {
    const close = mockBitmap(512, 256);
    const png = new Blob(["png"], { type: "image/png" });
    mockCanvas([png]);

    expect(await ScaleImageToBlob(new Blob(["x"]))).toBe(png);
    expect(close).toHaveBeenCalled();
  });

  it("does not scale a small picture up, and falls back to webp when png is too large", async () => {
    mockBitmap(0, 0);
    const big = new Blob([new Uint8Array(100)], { type: "image/png" });
    const webp = new Blob(["w"], { type: "image/webp" });
    mockCanvas([big, webp]);

    expect(await ScaleImageToBlob(new Blob(["x"]), 128, 10)).toBe(webp);
  });

  it("returns null when nothing fits or the browser makes another type", async () => {
    mockBitmap(10, 10);
    mockCanvas([new Blob(["a"], { type: "image/png" }), null]);
    expect(await ScaleImageToBlob(new Blob(["x"]), 128, 0)).toBeNull();
  });

  it("falls back to jpeg when png and webp are too large (a photo, or a browser without webp)", async () => {
    mockBitmap(512, 512);
    const big = new Blob([new Uint8Array(100)], { type: "image/png" });
    const jpeg = new Blob(["j"], { type: "image/jpeg" });
    // png, webp (browser makes png instead), then jpeg
    mockCanvas([big, big, jpeg]);

    expect(await ScaleImageToBlob(new Blob(["x"]), 128, 10)).toBe(jpeg);
  });
});

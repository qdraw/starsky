import { createHash } from "node:crypto";
import { Sha256 } from "./sha256";

const bytes = (text: string) => new Uint8Array(Buffer.from(text, "utf8"));
const reference = (data: Uint8Array) => createHash("sha256").update(data).digest("hex");

describe("Sha256", () => {
  it("empty input", () => {
    expect(new Sha256().digestHex()).toBe(
      "e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855"
    );
  });

  it("abc", () => {
    expect(new Sha256().update(bytes("abc")).digestHex()).toBe(
      "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad"
    );
  });

  it("two block message (padding spills into an extra block)", () => {
    const text = "abcdbcdecdefdefgefghfghighijhijkijkljklmklmnlmnomnopnopq";
    expect(new Sha256().update(bytes(text)).digestHex()).toBe(
      "248d6a61d20638b8e5c026930c3e6039a33ce45964ff2167f6ecedd419db06c1"
    );
  });

  it.each([0, 1, 55, 56, 63, 64, 65, 119, 120, 1000])("matches node for %i bytes", (length) => {
    const data = Uint8Array.from({ length }, (_, i) => (i * 31 + 7) % 256);
    expect(new Sha256().update(data).digestHex()).toBe(reference(data));
  });

  it.each([1, 3, 7, 63, 64, 65, 100])("same result when fed in parts of %i bytes", (part) => {
    const data = Uint8Array.from({ length: 1234 }, (_, i) => (i * 13 + 5) % 256);
    const hash = new Sha256();
    for (let start = 0; start < data.length; start += part) {
      hash.update(data.subarray(start, start + part));
    }
    expect(hash.digestHex()).toBe(reference(data));
  });
});

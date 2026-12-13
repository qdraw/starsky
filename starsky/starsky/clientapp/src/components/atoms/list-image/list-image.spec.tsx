import { createEvent, fireEvent, screen, waitFor } from "@testing-library/dom";
import { render } from "@testing-library/react";
import * as useIntersection from "../../../hooks/use-intersection-observer";
import { ImageFormat } from "../../../interfaces/IFileIndexItem";
import { UrlQuery } from "../../../shared/url/url-query";
import ListImage from "./list-image";

jest.mock("../../../hooks/use-intersection-observer");

describe("ListImageTest", () => {
  it("renders", () => {
    const item = render(
      <ListImage filePath={""} alt={"alt"} fileHash={"src"} imageFormat={ImageFormat.jpg} />
    );
    expect(item).toBeTruthy();
  });

  it("useIntersection = true", () => {
    (useIntersection.default as jest.Mock<boolean>).mockImplementation(() => true);
    const element = render(
      <ListImage filePath={""} fileHash={"test.jpg"} imageFormat={ImageFormat.jpg}>
        test
      </ListImage>
    );

    const img = screen.queryAllByTestId("list-image-img")[0] as HTMLImageElement;

    const keyDownEvent = createEvent.load(img, {
      key: "x",
      code: "x"
    });

    fireEvent(img, keyDownEvent);

    expect(img).not.toBeNull();
    expect(img.src).toContain(new UrlQuery().UrlThumbnailImage("test.jpg", "", false));

    element.unmount();
  });

  it("img-box--error null", () => {
    const element = render(
      <ListImage filePath={""} imageFormat={ImageFormat.jpg} fileHash={"null"} />
    );

    const img = screen.queryAllByTestId("list-image-img-error")[0] as HTMLImageElement;

    expect(img).not.toBeNull();
    expect(img.className).toContain("img-box--error");

    element.unmount();
  });

  it("should have correct class name when error is true", async () => {
    const props = {
      fileHash: "abc123",
      alt: "test image",
      imageFormat: ImageFormat.jpg,
      filePath: ""
    };

    jest.spyOn(useIntersection, "default").mockReturnValue(true);
    const container = render(<ListImage {...props} />);

    const imgBox = screen.getByTestId("list-image-img-parent-div");
    const img = screen.getByTestId("list-image-img");

    fireEvent.error(img);

    await waitFor(() => expect(imgBox.className).toContain("img-box--error"));
    container.unmount();
  });

  it("unknown type", async () => {
    const props = {
      fileHash: "abc123",
      alt: "test image",
      imageFormat: ImageFormat.unknown,
      filePath: ""
    };

    jest.spyOn(useIntersection, "default").mockReturnValue(true);
    const container = render(<ListImage {...props} />);

    const imgBox = screen.getByTestId("list-image-img-error");
    expect(imgBox.className).toContain("img-box--unsupported");
    container.unmount();
  });

  it.each([ImageFormat.m4a, ImageFormat.mp3, ImageFormat.aac, ImageFormat.wav])(
    "%s loads a thumbnail",
    (imageFormat) => {
      jest.spyOn(useIntersection, "default").mockReturnValue(true);
      const container = render(
        <ListImage fileHash="abc123" imageFormat={imageFormat} filePath="" />
      );

      expect(screen.queryByTestId("list-image-img-error")).toBeNull();
      expect(screen.getByTestId("list-image-img")).toBeTruthy();
      container.unmount();
    }
  );

  it("gpx loads the thumbnail and falls back to the gpx icon on error", async () => {
    jest.spyOn(useIntersection, "default").mockReturnValue(true);
    const container = render(
      <ListImage filePath={"/test.gpx"} imageFormat={ImageFormat.gpx} fileHash={"abc123"} />
    );

    // not shown as unsupported icon directly, the thumbnail is requested
    expect(screen.queryAllByTestId("list-image-img-error")).toHaveLength(0);
    const img = screen.getByTestId("list-image-img") as HTMLImageElement;
    expect(img.src).toContain("abc123");

    fireEvent.error(img);
    const imgBox = screen.getByTestId("list-image-img-parent-div");
    await waitFor(() => expect(imgBox.className).toContain("img-box--gpx"));
    container.unmount();
  });

  it("img-box--error null 2", () => {
    const element = render(
      <ListImage filePath={""} imageFormat={ImageFormat.jpg} fileHash={"null"} />
    );

    const img = screen.queryAllByTestId("list-image-img-error")[0] as HTMLImageElement;

    expect(img).not.toBeNull();
    expect(img.className).toContain("img-box--error");

    element.unmount();
  });
});

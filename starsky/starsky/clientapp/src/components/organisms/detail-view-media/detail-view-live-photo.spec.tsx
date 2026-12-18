import { act, fireEvent, render, screen } from "@testing-library/react";
import DetailViewLivePhoto from "./detail-view-live-photo";

describe("DetailViewLivePhoto", () => {
  let playSpy: jest.SpyInstance;

  beforeEach(() => {
    // jsdom does not implement media playback
    playSpy = jest
      .spyOn(window.HTMLMediaElement.prototype, "play")
      .mockImplementation(() => Promise.resolve());
  });

  afterEach(() => {
    playSpy.mockRestore();
  });

  it("renders nothing without a video path", () => {
    const { container } = render(<DetailViewLivePhoto />);
    expect(container.innerHTML).toBe("");
  });

  it("preloads the video in the background, hidden until it is used", () => {
    render(<DetailViewLivePhoto videoPath="/a/IMG_1.mov" />);
    expect(screen.getByTestId("live-photo-badge")).toBeTruthy();
    const video = screen.getByTestId("live-photo-video");
    expect(video.getAttribute("preload")).toBe("auto");
    expect(video.className).not.toContain("live-photo-video--playing");
    expect(playSpy).not.toHaveBeenCalled();
  });

  it("plays the mov on pointer enter and stops on pointer leave", async () => {
    render(<DetailViewLivePhoto videoPath="/a/IMG_1.mov" />);
    const badge = screen.getByTestId("live-photo-badge");

    await act(async () => {
      fireEvent.pointerEnter(badge);
    });
    const video = screen.getByTestId("live-photo-video");
    expect(video.className).toContain("--playing");
    expect(video.getAttribute("src")).toContain("/api/download-photo?f=/a/IMG_1.mov");
    expect(video.getAttribute("src")).toContain("isThumbnail=false");
    expect(playSpy).toHaveBeenCalled();

    await act(async () => {
      fireEvent.pointerLeave(badge);
    });
    expect(screen.getByTestId("live-photo-video").className).not.toContain("--playing");
  });

  it("plays on focus and stops on blur (keyboard)", async () => {
    render(<DetailViewLivePhoto videoPath="/a/IMG_1.mov" />);
    const badge = screen.getByTestId("live-photo-badge");

    await act(async () => {
      fireEvent.focus(badge);
    });
    expect(screen.getByTestId("live-photo-video").className).toContain("--playing");

    await act(async () => {
      fireEvent.blur(badge);
    });
    expect(screen.getByTestId("live-photo-video").className).not.toContain("--playing");
  });

  it("hides the video when it has ended", async () => {
    render(<DetailViewLivePhoto videoPath="/a/IMG_1.mov" />);
    await act(async () => {
      fireEvent.pointerEnter(screen.getByTestId("live-photo-badge"));
    });
    await act(async () => {
      fireEvent.ended(screen.getByTestId("live-photo-video"));
    });
    expect(screen.getByTestId("live-photo-video").className).not.toContain("--playing");
  });

  it("falls back to the still when playback is rejected", async () => {
    playSpy.mockImplementation(() => Promise.reject(new Error("NotSupportedError")));
    render(<DetailViewLivePhoto videoPath="/a/IMG_1.mov" />);
    await act(async () => {
      fireEvent.pointerEnter(screen.getByTestId("live-photo-badge"));
    });
    expect(screen.getByTestId("live-photo-video").className).not.toContain("--playing");
  });

  it("stops playing when another photo is opened", async () => {
    const { rerender } = render(<DetailViewLivePhoto videoPath="/a/IMG_1.mov" />);
    await act(async () => {
      fireEvent.pointerEnter(screen.getByTestId("live-photo-badge"));
    });
    expect(screen.getByTestId("live-photo-video").className).toContain("--playing");

    rerender(<DetailViewLivePhoto videoPath="/a/IMG_2.mov" />);
    const next = screen.getByTestId("live-photo-video");
    expect(next.className).not.toContain("--playing");
    expect(next.getAttribute("src")).toContain("IMG_2.mov");
  });
});

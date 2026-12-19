import { act, fireEvent, render, screen } from "@testing-library/react";
import DetailViewLivePhoto, { LivePhotoModeStorageName } from "./detail-view-live-photo";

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
    localStorage.removeItem(LivePhotoModeStorageName);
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

  describe("mode menu (Live / Loop)", () => {
    it("is closed by default and plays once (no loop)", () => {
      render(<DetailViewLivePhoto videoPath="/a/IMG_1.mov" />);
      expect(screen.queryByTestId("live-photo-menu")).toBeNull();
      expect((screen.getByTestId("live-photo-video") as HTMLVideoElement).loop).toBe(false);
    });

    it("opens with both options and Live checked", () => {
      render(<DetailViewLivePhoto videoPath="/a/IMG_1.mov" />);
      fireEvent.click(screen.getByTestId("live-photo-badge"));

      expect(screen.getByTestId("live-photo-menu")).toBeTruthy();
      expect(screen.getByTestId("live-photo-mode-live").getAttribute("aria-checked")).toBe("true");
      expect(screen.getByTestId("live-photo-mode-loop").getAttribute("aria-checked")).toBe("false");
    });

    it("choosing Loop repeats the video, closes the menu and keeps it for the next photo", () => {
      const { rerender } = render(<DetailViewLivePhoto videoPath="/a/IMG_1.mov" />);
      fireEvent.click(screen.getByTestId("live-photo-badge"));
      fireEvent.click(screen.getByTestId("live-photo-mode-loop"));

      expect(screen.queryByTestId("live-photo-menu")).toBeNull();
      expect((screen.getByTestId("live-photo-video") as HTMLVideoElement).loop).toBe(true);
      expect(localStorage.getItem(LivePhotoModeStorageName)).toBe("loop");

      rerender(<DetailViewLivePhoto videoPath="/a/IMG_2.mov" />);
      expect((screen.getByTestId("live-photo-video") as HTMLVideoElement).loop).toBe(true);
      fireEvent.click(screen.getByTestId("live-photo-badge"));
      expect(screen.getByTestId("live-photo-mode-loop").getAttribute("aria-checked")).toBe("true");
    });

    it("keeps Loop when the detail view is left and opened again", () => {
      const { unmount } = render(<DetailViewLivePhoto videoPath="/a/IMG_1.mov" />);
      fireEvent.click(screen.getByTestId("live-photo-badge"));
      fireEvent.click(screen.getByTestId("live-photo-mode-loop"));
      unmount();

      render(<DetailViewLivePhoto videoPath="/a/IMG_1.mov" />);
      expect((screen.getByTestId("live-photo-video") as HTMLVideoElement).loop).toBe(true);
    });

    it("goes back to Live when Escape is pressed in Loop mode", async () => {
      localStorage.setItem(LivePhotoModeStorageName, "loop");
      render(<DetailViewLivePhoto videoPath="/a/IMG_1.mov" />);
      await act(async () => {});
      expect(screen.getByTestId("live-photo-video").className).toContain("--playing");

      await act(async () => {
        fireEvent.keyDown(document, { key: "Escape" });
      });

      expect(localStorage.getItem(LivePhotoModeStorageName)).toBe("live");
      expect((screen.getByTestId("live-photo-video") as HTMLVideoElement).loop).toBe(false);
      expect(screen.getByTestId("live-photo-video").className).not.toContain("--playing");
    });

    it("other keys do not leave Loop mode", async () => {
      localStorage.setItem(LivePhotoModeStorageName, "loop");
      render(<DetailViewLivePhoto videoPath="/a/IMG_1.mov" />);
      await act(async () => {
        fireEvent.keyDown(document, { key: "ArrowRight" });
      });
      expect((screen.getByTestId("live-photo-video") as HTMLVideoElement).loop).toBe(true);
    });

    it("keeps repeating in Loop mode without hovering, also after the pointer leaves", async () => {
      localStorage.setItem(LivePhotoModeStorageName, "loop");
      render(<DetailViewLivePhoto videoPath="/a/IMG_1.mov" />);
      await act(async () => {});

      const video = screen.getByTestId("live-photo-video");
      expect(video.className).toContain("--playing");
      expect(playSpy).toHaveBeenCalled();

      const badge = screen.getByTestId("live-photo-badge");
      await act(async () => {
        fireEvent.pointerEnter(badge);
      });
      await act(async () => {
        fireEvent.pointerLeave(badge);
      });
      expect(screen.getByTestId("live-photo-video").className).toContain("--playing");
    });

    it("starts repeating when the video path arrives after the first render (page reload)", async () => {
      localStorage.setItem(LivePhotoModeStorageName, "loop");
      // after a reload the detail view renders before the api has answered
      const { rerender } = render(<DetailViewLivePhoto />);
      await act(async () => {});
      expect(playSpy).not.toHaveBeenCalled();

      rerender(<DetailViewLivePhoto videoPath="/a/IMG_1.mov" />);
      await act(async () => {});

      expect(playSpy).toHaveBeenCalledTimes(1);
      expect(screen.getByTestId("live-photo-video").className).toContain("--playing");
    });

    it("keeps repeating on the next photo in Loop mode", async () => {
      localStorage.setItem(LivePhotoModeStorageName, "loop");
      const { rerender } = render(<DetailViewLivePhoto videoPath="/a/IMG_1.mov" />);
      await act(async () => {});
      expect(playSpy).toHaveBeenCalledTimes(1);

      rerender(<DetailViewLivePhoto videoPath="/a/IMG_2.mov" />);
      await act(async () => {});

      expect(playSpy).toHaveBeenCalledTimes(2);
      expect(screen.getByTestId("live-photo-video").className).toContain("--playing");
    });

    it("falls back to the still when the video element reports an error", async () => {
      localStorage.setItem(LivePhotoModeStorageName, "loop");
      render(<DetailViewLivePhoto videoPath="/a/IMG_1.mov" />);
      await act(async () => {});
      expect(screen.getByTestId("live-photo-video").className).toContain("--playing");

      await act(async () => {
        fireEvent.error(screen.getByTestId("live-photo-video"));
      });
      expect(screen.getByTestId("live-photo-video").className).not.toContain("--playing");
    });

    it("starts repeating when switching to Loop and stops when switching back to Live", async () => {
      render(<DetailViewLivePhoto videoPath="/a/IMG_1.mov" />);
      expect(screen.getByTestId("live-photo-video").className).not.toContain("--playing");

      fireEvent.click(screen.getByTestId("live-photo-badge"));
      await act(async () => {
        fireEvent.click(screen.getByTestId("live-photo-mode-loop"));
      });
      expect(screen.getByTestId("live-photo-video").className).toContain("--playing");

      fireEvent.click(screen.getByTestId("live-photo-badge"));
      await act(async () => {
        fireEvent.click(screen.getByTestId("live-photo-mode-live"));
      });
      expect(screen.getByTestId("live-photo-video").className).not.toContain("--playing");
    });

    it("does not keep retrying in Loop mode when playback fails", async () => {
      localStorage.setItem(LivePhotoModeStorageName, "loop");
      playSpy.mockImplementation(() => Promise.reject(new Error("NotSupportedError")));
      render(<DetailViewLivePhoto videoPath="/a/IMG_1.mov" />);
      await act(async () => {});

      expect(screen.getByTestId("live-photo-video").className).not.toContain("--playing");
      expect(playSpy).toHaveBeenCalledTimes(1);
    });

    it("choosing Live again switches back to play once", () => {
      localStorage.setItem(LivePhotoModeStorageName, "loop");
      render(<DetailViewLivePhoto videoPath="/a/IMG_1.mov" />);
      fireEvent.click(screen.getByTestId("live-photo-badge"));
      fireEvent.click(screen.getByTestId("live-photo-mode-live"));

      expect((screen.getByTestId("live-photo-video") as HTMLVideoElement).loop).toBe(false);
      expect(localStorage.getItem(LivePhotoModeStorageName)).toBe("live");
    });

    it("ignores an invalid stored value", () => {
      localStorage.setItem(LivePhotoModeStorageName, "bounce");
      render(<DetailViewLivePhoto videoPath="/a/IMG_1.mov" />);
      expect((screen.getByTestId("live-photo-video") as HTMLVideoElement).loop).toBe(false);
    });

    it("closes on Escape and on a click outside", () => {
      render(<DetailViewLivePhoto videoPath="/a/IMG_1.mov" />);
      fireEvent.click(screen.getByTestId("live-photo-badge"));
      fireEvent.keyDown(screen.getByTestId("live-photo-menu"), { key: "Escape" });
      expect(screen.queryByTestId("live-photo-menu")).toBeNull();

      fireEvent.click(screen.getByTestId("live-photo-badge"));
      expect(screen.getByTestId("live-photo-menu")).toBeTruthy();
      fireEvent.pointerDown(document.body);
      expect(screen.queryByTestId("live-photo-menu")).toBeNull();
    });

    it("closes the menu when another photo is opened", () => {
      const { rerender } = render(<DetailViewLivePhoto videoPath="/a/IMG_1.mov" />);
      fireEvent.click(screen.getByTestId("live-photo-badge"));
      rerender(<DetailViewLivePhoto videoPath="/a/IMG_2.mov" />);
      expect(screen.queryByTestId("live-photo-menu")).toBeNull();
    });
  });
});

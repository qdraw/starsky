import React, { useEffect, useRef, useState } from "react";
import useGlobalSettings from "../../../hooks/use-global-settings";
import localization from "../../../localization/localization.json";
import { Language } from "../../../shared/language";
import { URLPath } from "../../../shared/url/url-path";
import { UrlQuery } from "../../../shared/url/url-query";

type DetailViewLivePhotoProps = {
  /** sub path of the .mov, empty when the item is not a Live Photo */
  videoPath?: string;
};

/** live: play once, loop: repeat while the badge is hovered (like iOS) */
export type LivePhotoMode = "live" | "loop";

export const LivePhotoModeStorageName = "livePhotoMode";

function readStoredMode(): LivePhotoMode {
  return localStorage.getItem(LivePhotoModeStorageName) === "loop" ? "loop" : "live";
}

/** Concentric circles with a dotted outer ring, the iOS Live Photos icon */
const LiveIcon: React.FunctionComponent = () => (
  <svg viewBox="0 0 24 24" width="22" height="22" aria-hidden="true" className="live-photo-icon">
    <circle
      cx="12"
      cy="12"
      r="10.5"
      fill="none"
      stroke="currentColor"
      strokeDasharray="0.1 2.6"
      strokeLinecap="round"
      strokeWidth="1.6"
    />
    <circle cx="12" cy="12" r="6.5" fill="none" stroke="currentColor" strokeWidth="1.6" />
    <circle cx="12" cy="12" r="2.6" fill="currentColor" />
  </svg>
);

/** Dotted ring with a looping stroke, the iOS Loop icon */
const LoopIcon: React.FunctionComponent = () => (
  <svg viewBox="0 0 24 24" width="22" height="22" aria-hidden="true" className="live-photo-icon">
    <circle
      cx="12"
      cy="12"
      r="10.5"
      fill="none"
      stroke="currentColor"
      strokeDasharray="0.1 2.6"
      strokeLinecap="round"
      strokeWidth="1.6"
    />
    <path
      d="M8.5 15.5c-1.6-1.2-1.8-3.8-.2-5.5 1.6-1.7 4.4-1.9 6-.4 1.5 1.4 1.4 3.6-.1 4.6-1.4.9-3.1.4-3.5-1"
      fill="none"
      stroke="currentColor"
      strokeLinecap="round"
      strokeWidth="1.6"
    />
    <path d="M7.5 17h5" fill="none" stroke="currentColor" strokeLinecap="round" strokeWidth="1.6" />
  </svg>
);

/**
 * Badge on top of a Live Photo that plays the paired .mov over the still while it is
 * hovered, pressed (touch) or focused. Clicking the badge opens the same two options as iOS:
 * Live (play once) and Loop (repeat continuously, without hovering). The .mov is preloaded as soon as the detail view
 * opens, so playback starts without waiting for the download.
 */
const DetailViewLivePhoto: React.FunctionComponent<DetailViewLivePhotoProps> = ({ videoPath }) => {
  const settings = useGlobalSettings();
  const language = new Language(settings.language);
  const label = language.key(localization.LivePhoto);
  const modeLabels: Record<LivePhotoMode, string> = {
    live: language.key(localization.LivePhotoModeLive),
    loop: language.key(localization.LivePhotoModeLoop)
  };

  const [playing, setPlaying] = useState(false);
  // the browser could not play the file, so Loop must not keep trying
  const [failed, setFailed] = useState(false);
  const [mode, setMode] = useState<LivePhotoMode>(readStoredMode);
  const [menuOpen, setMenuOpen] = useState(false);
  const videoRef = useRef<HTMLVideoElement>(null);
  const containerRef = useRef<HTMLDivElement>(null);

  // Loop keeps repeating without hovering (like iOS), Live only plays while the badge is used
  const active = !failed && (mode === "loop" || playing);

  // another photo should never start playing
  useEffect(() => {
    setPlaying(false);
    setFailed(false);
    setMenuOpen(false);
  }, [videoPath]);

  useEffect(() => {
    const video = videoRef.current;
    if (!video) return;
    if (!active) {
      video.pause();
      video.currentTime = 0;
      return;
    }
    // play() rejects when the browser can not decode the file (e.g. hevc in some browsers)
    // or when the pointer left before it started; the still stays visible then
    video.play()?.catch(() => {
      setPlaying(false);
      setFailed(true);
    });
    // videoPath: the <video> is (re)created when it arrives after a reload or changes with the
    // next photo, and `active` stays true then, so without it Loop would not start again
  }, [active, videoPath]);

  // Escape closes the menu and is the way out of Loop: it goes back to Live (it also leaves
  // the detail view). Without it Loop keeps repeating, also on the next photo and visit.
  // A document listener, so no keyboard handler is needed on a non-interactive element.
  useEffect(() => {
    if (mode !== "loop" && !menuOpen) return;
    const onKeyDown = (event: KeyboardEvent) => {
      if (event.key !== "Escape") return;
      setMenuOpen(false);
      if (mode !== "loop") return;
      setMode("live");
      localStorage.setItem(LivePhotoModeStorageName, "live");
    };
    document.addEventListener("keydown", onKeyDown);
    return () => document.removeEventListener("keydown", onKeyDown);
  }, [mode, menuOpen]);

  // close the menu on a click elsewhere
  useEffect(() => {
    if (!menuOpen) return;
    const onPointerDown = (event: PointerEvent) => {
      if (!containerRef.current?.contains(event.target as Node)) setMenuOpen(false);
    };
    document.addEventListener("pointerdown", onPointerDown);
    return () => document.removeEventListener("pointerdown", onPointerDown);
  }, [menuOpen]);

  if (!videoPath) return null;

  const src = new UrlQuery().UrlDownloadPhotoApi(new URLPath().encodeURI(videoPath), false);

  function selectMode(next: LivePhotoMode) {
    setMode(next);
    localStorage.setItem(LivePhotoModeStorageName, next);
    setMenuOpen(false);
  }

  return (
    <>
      {/* always mounted so the browser buffers it in the background, hidden until played;
          key: a new photo needs a fresh element, otherwise the old file keeps playing */}
      <video
        key={src}
        ref={videoRef}
        className={active ? "live-photo-video live-photo-video--playing" : "live-photo-video"}
        data-test="live-photo-video"
        src={src}
        preload="auto"
        playsInline={true}
        muted={true}
        loop={mode === "loop"}
        controls={false}
        onEnded={() => setPlaying(false)}
        onError={() => {
          setPlaying(false);
          setFailed(true);
        }}
      />
      <div className="live-photo-controls" ref={containerRef}>
        <button
          type="button"
          className="live-photo-badge"
          data-test="live-photo-badge"
          aria-label={label}
          aria-haspopup="menu"
          aria-expanded={menuOpen}
          onClick={() => setMenuOpen((open) => !open)}
          onPointerEnter={() => setPlaying(true)}
          onPointerLeave={() => setPlaying(false)}
          onFocus={() => setPlaying(true)}
          onBlur={() => setPlaying(false)}
        >
          {mode === "loop" ? <LoopIcon /> : <LiveIcon />}
          {label}
        </button>
        {menuOpen ? (
          <div className="live-photo-menu" role="menu" data-test="live-photo-menu">
            {(["live", "loop"] as LivePhotoMode[]).map((option) => (
              <button
                key={option}
                type="button"
                role="menuitemradio"
                aria-checked={mode === option}
                className="live-photo-menu-item"
                data-test={`live-photo-mode-${option}`}
                onClick={() => selectMode(option)}
              >
                <span className="live-photo-menu-check" aria-hidden="true">
                  {mode === option ? "✓" : ""}
                </span>
                {option === "live" ? <LiveIcon /> : <LoopIcon />}
                <span>{modeLabels[option]}</span>
              </button>
            ))}
          </div>
        ) : null}
      </div>
    </>
  );
};

export default DetailViewLivePhoto;

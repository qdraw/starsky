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

/**
 * Badge on top of a Live Photo that plays the paired .mov over the still while it is
 * hovered, pressed (touch) or focused. The .mov is preloaded as soon as the detail view
 * opens, so playback starts without waiting for the download.
 */
const DetailViewLivePhoto: React.FunctionComponent<DetailViewLivePhotoProps> = ({ videoPath }) => {
  const settings = useGlobalSettings();
  const label = new Language(settings.language).key(localization.LivePhoto);

  const [playing, setPlaying] = useState(false);
  const videoRef = useRef<HTMLVideoElement>(null);

  // another photo should never start playing
  useEffect(() => {
    setPlaying(false);
  }, [videoPath]);

  useEffect(() => {
    const video = videoRef.current;
    if (!video) return;
    if (!playing) {
      video.pause();
      video.currentTime = 0;
      return;
    }
    // play() rejects when the browser can not decode the file (e.g. hevc in some browsers)
    // or when the pointer left before it started; the still stays visible then
    video.play()?.catch(() => setPlaying(false));
  }, [playing]);

  if (!videoPath) return null;

  const src = new UrlQuery().UrlDownloadPhotoApi(new URLPath().encodeURI(videoPath), false);

  return (
    <>
      {/* always mounted so the browser buffers it in the background, hidden until played;
          key: a new photo needs a fresh element, otherwise the old file keeps playing */}
      <video
        key={src}
        ref={videoRef}
        className={playing ? "live-photo-video live-photo-video--playing" : "live-photo-video"}
        data-test="live-photo-video"
        src={src}
        preload="auto"
        playsInline={true}
        muted={true}
        controls={false}
        onEnded={() => setPlaying(false)}
        onError={() => setPlaying(false)}
      />
      <button
        type="button"
        className="live-photo-badge"
        data-test="live-photo-badge"
        aria-label={label}
        onPointerEnter={() => setPlaying(true)}
        onPointerLeave={() => setPlaying(false)}
        onFocus={() => setPlaying(true)}
        onBlur={() => setPlaying(false)}
      >
        {label}
      </button>
    </>
  );
};

export default DetailViewLivePhoto;

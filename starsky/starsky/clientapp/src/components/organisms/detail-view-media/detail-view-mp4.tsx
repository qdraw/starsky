import React, { memo, useEffect, useRef, useState } from "react";
import { DetailViewContext } from "../../../contexts/detailview-context";
import useGlobalSettings from "../../../hooks/use-global-settings";
import useLocation from "../../../hooks/use-location/use-location";
import { IExifStatus } from "../../../interfaces/IExifStatus";
import localization from "../../../localization/localization.json";
import { Language } from "../../../shared/language";
import { URLPath } from "../../../shared/url/url-path";
import { UrlQuery } from "../../../shared/url/url-query";
import Notification, { NotificationType } from "../../atoms/notification/notification";
import Preloader from "../../atoms/preloader/preloader";
import { Controls } from "./internal/controls";
import { GetVideoClassName } from "./internal/get-video-class-name";
import { PlayPause } from "./internal/play-pause";
import { SetDefaultEffect } from "./internal/set-default-effect";
import { TimeUpdate } from "./internal/time-update";
import { Waiting } from "./internal/waiting";

type DetailViewMp4Props = {
  /** m4a and other audio-only files: render an audio element instead of a video element */
  audioOnly?: boolean;
  /** mime type of the audio source, m4a is the default */
  audioType?: string;
};

const DetailViewMp4: React.FunctionComponent<DetailViewMp4Props> = memo(
  ({ audioOnly, audioType = "audio/mp4" }) => {
    // content
    const settings = useGlobalSettings();
    const language = new Language(settings.language);

    const MessageVideoNotFound = language.key(localization.MessageVideoNotFound);
    const MessageVideoPlayBackError = language.key(localization.MessageVideoPlayBackError);

    const history = useLocation();

    // preloading icon
    const [isLoading, setIsLoading] = useState(false);
    const [isError, setIsError] = useState("");
    const { state } = React.useContext(DetailViewContext);

    /** update to make useEffect simpler te read */
    const [downloadPhotoApi, setDownloadPhotoApi] = useState(
      new UrlQuery().UrlDownloadPhotoApi(
        new URLPath().encodeURI(new URLPath().getFilePath(history.location.search)),
        false
      )
    );

    useEffect(() => {
      SetDefaultEffect(
        history.location.search,
        setDownloadPhotoApi,
        videoRef,
        scrubberRef,
        progressRef,
        timeRef
      );
      // es_lint-disable-next-line react-hooks/exhaustive-deps // https://github.com/facebook/react/pull/30774
    }, [new URLPath().getFilePath(history.location.search)]);

    // Check if media is found
    useEffect(() => {
      if (!state?.fileIndexItem?.status) return;
      if (state.fileIndexItem.status === IExifStatus.NotFoundSourceMissing) {
        setIsError(MessageVideoNotFound);
        return;
      }
      setIsError("");
    }, [state, MessageVideoNotFound]);

    // shared by <video> and <audio>, the playback helpers only use the HTMLMediaElement api
    const videoRef = useRef<HTMLMediaElement>(null);
    const progressRef = useRef<HTMLProgressElement>(null);
    const scrubberRef = useRef<HTMLSpanElement>(null);
    const timeRef = useRef<HTMLSpanElement>(null);

    const [paused, setPaused] = useState(true);
    const [started, setStarted] = useState(false);

    const videoRefCurrent = videoRef.current;
    useEffect(() => {
      if (!videoRefCurrent) return;
      // when video ends
      videoRefCurrent.addEventListener("ended", setPausedTrue);
      // As the video is playing, update the progress bar
      videoRefCurrent.addEventListener("timeupdate", () =>
        TimeUpdate(videoRef, setIsLoading, progressRef, scrubberRef, timeRef)
      );
      videoRefCurrent.addEventListener("waiting", () => Waiting(videoRef, setIsLoading));

      return () => {
        // Unbind the event listener on clean up
        if (!videoRefCurrent) return;
        videoRefCurrent.removeEventListener("ended", setPausedTrue);
        videoRefCurrent.removeEventListener("timeupdate", () =>
          TimeUpdate(videoRef, setIsLoading, progressRef, scrubberRef, timeRef)
        );
        videoRefCurrent.removeEventListener("waiting", () => Waiting(videoRef, setIsLoading));
      };
    }, [videoRefCurrent]);

    function setPausedTrue() {
      setPaused(true);
    }

    return (
      <>
        {isLoading ? <Preloader isWhite={false} isOverlay={false} /> : ""}
        {isError ? (
          <Notification callback={() => setIsError("")} type={NotificationType.danger}>
            {isError}
          </Notification>
        ) : null}

        {isError ? null : (
          <figure
            data-test={audioOnly ? "audio-figure" : "video"}
            className={GetVideoClassName(paused, started) + (audioOnly ? " audio" : "")}
            onKeyDown={(event) => {
              if (event.key === "Enter") {
                PlayPause(
                  videoRef,
                  setIsError,
                  MessageVideoPlayBackError,
                  setStarted,
                  paused,
                  setPaused,
                  setIsLoading
                );
                TimeUpdate(videoRef, setIsLoading, progressRef, scrubberRef, timeRef);
              }
            }}
            onClick={() => {
              PlayPause(
                videoRef,
                setIsError,
                MessageVideoPlayBackError,
                setStarted,
                paused,
                setPaused,
                setIsLoading
              );
              TimeUpdate(videoRef, setIsLoading, progressRef, scrubberRef, timeRef);
            }}
          >
            {audioOnly ? (
              <audio
                ref={videoRef as React.RefObject<HTMLAudioElement>}
                controls={false}
                preload="metadata"
                data-test="audio"
              >
                <track kind="captions" />
                <source src={downloadPhotoApi} type={audioType} />
              </audio>
            ) : (
              <video
                playsInline={true}
                ref={videoRef as React.RefObject<HTMLVideoElement>}
                controls={false}
                preload="metadata"
              >
                <track kind="captions" src={downloadPhotoApi.replaceAll("mp4", "srt")} />
                <source src={downloadPhotoApi} type="video/mp4" />
              </video>
            )}
            <Controls
              progressRef={progressRef}
              scrubberRef={scrubberRef}
              videoRef={videoRef}
              paused={paused}
              setPaused={setPaused}
              setIsError={setIsError}
              setStarted={setStarted}
              setIsLoading={setIsLoading}
              timeRef={timeRef}
            />
          </figure>
        )}
      </>
    );
  }
);
export default DetailViewMp4;

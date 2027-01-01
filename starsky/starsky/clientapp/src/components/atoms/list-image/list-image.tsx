import React, { memo, useEffect, useRef, useState } from "react";
import useIntersection from "../../../hooks/use-intersection-observer";
import useLocation from "../../../hooks/use-location/use-location";
import { ImageFormat } from "../../../interfaces/IFileIndexItem";
import { URLPath } from "../../../shared/url/url-path";
import { UrlQuery } from "../../../shared/url/url-query";

interface IListImageProps {
  children?: React.ReactNode;
  fileHash: string;
  filePath: string;
  imageFormat?: ImageFormat;
  alt?: string;
}

/**
 * Since vite does inline images for small images this is hard coded
 */
const emptyImageUrl = "empty-image.gif";

/**
 * Used inside archive/search
 */
const ListImage: React.FunctionComponent<IListImageProps> = memo((props) => {
  const target = useRef<HTMLDivElement>(null);
  const alt = props.alt ?? "afbeelding";

  const [src, setSrc] = useState(props.fileHash);

  const alwaysLoadImage = localStorage.getItem("alwaysLoadImage") === "true";

  // Reset Loading after changing page
  const [isLoading, setIsLoading] = useState(true);
  const [error, setError] = useState(false);

  // to update the url, and trigger loading if the url is changed
  useEffect(() => {
    setError(false);
    setIsLoading(true);
  }, [props.fileHash]);

  const intersected = useIntersection(target, {
    rootMargin: "250px",
    once: true,
    threshold: 0.3
  });
  // threshold = indicate at what percentage of the target's visibility the callback is executed. (default = 0)

  // to stop loading images after a url change
  const history = useLocation();
  const historyLocation = history.location.search;

  useEffect(() => {
    // use ?f only to support details
    // need to refresh
    if (
      new URLPath().getFilePath(historyLocation) !==
        new URLPath().getFilePath(history.location.search) &&
      isLoading
    ) {
      // data:images are blocked by a strict CSP
      setSrc(emptyImageUrl); // 26 bytes
      return;
    }
    setSrc(new UrlQuery().UrlThumbnailImage(props.fileHash, props.filePath, alwaysLoadImage));
  }, [props.fileHash, history.location.search, historyLocation, isLoading, alwaysLoadImage]);

  if (
    props.fileHash === "null" ||
    props.fileHash === null ||
    !props.fileHash ||
    !props.imageFormat
  ) {
    return <div ref={target} data-test="list-image-img-error" className="img-box--error" />;
  }

  // formats without a thumbnail are shown as an icon
  if (
    props.imageFormat !== ImageFormat.bmp &&
    props.imageFormat !== ImageFormat.gif &&
    props.imageFormat !== ImageFormat.jpg &&
    props.imageFormat !== ImageFormat.webp &&
    props.imageFormat !== ImageFormat.png &&
    props.imageFormat !== ImageFormat.mp4 &&
    props.imageFormat !== ImageFormat.mjpeg &&
    props.imageFormat !== ImageFormat.mts &&
    props.imageFormat !== ImageFormat.m4a &&
    props.imageFormat !== ImageFormat.mp3 &&
    props.imageFormat !== ImageFormat.aac &&
    props.imageFormat !== ImageFormat.wav &&
    props.imageFormat !== ImageFormat.tiff &&
    props.imageFormat !== ImageFormat.arw &&
    props.imageFormat !== ImageFormat.dng &&
    props.imageFormat !== ImageFormat.nef &&
    props.imageFormat !== ImageFormat.raf &&
    props.imageFormat !== ImageFormat.cr2 &&
    props.imageFormat !== ImageFormat.cr3 &&
    props.imageFormat !== ImageFormat.orf &&
    props.imageFormat !== ImageFormat.rw2 &&
    props.imageFormat !== ImageFormat.pef &&
    props.imageFormat !== ImageFormat.fff &&
    props.imageFormat !== ImageFormat.x3f &&
    props.imageFormat !== ImageFormat.heic &&
    props.imageFormat !== ImageFormat.avif &&
    // a gpx thumbnail is a track on a map; when it is missing (e.g. too few points)
    // the error state falls back to the gpx icon
    props.imageFormat !== ImageFormat.gpx
  ) {
    return (
      <div
        ref={target}
        data-test="list-image-img-error"
        className={`img-box--error img-box--unsupported img-box--${props.imageFormat}`}
      />
    );
  }

  let className = "img-box";
  if (error) {
    className += ` img-box--error img-box--${props.imageFormat}`;
  } else if (isLoading) {
    className += " img-box--loading";
  }

  return (
    <div ref={target} className={className} data-test="list-image-img-parent-div">
      {intersected ? (
        <img /* NOSONAR(S6847) */
          src={src}
          alt={alt}
          data-test="list-image-img"
          onLoad={() => {
            setError(false);
            setIsLoading(false);
          }}
          onError={() => setError(true)}
        />
      ) : (
        <div className="img-box--loading" />
      )}
    </div>
  );
});

export default ListImage;

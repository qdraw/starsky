/* eslint-disable @typescript-eslint/no-explicit-any */
import { screen, waitFor } from "@testing-library/dom";
import { render } from "@testing-library/react";
import L from "leaflet";
import { act } from "react";
import { IConnectionDefault } from "../../../interfaces/IConnectionDefault";
import { Coordinates } from "../../../shared/coordinates-position.types";
import * as FetchXml from "../../../shared/fetch/fetch-xml";
import * as CurrentLocationButton from "../../atoms/current-location-button/current-location-button";
import { CurrentLocationButtonPropTypes } from "../../atoms/current-location-button/current-location-button";
import DetailViewGpx from "./detail-view-gpx";

describe("DetailViewGpx", () => {
  const responseString =
    '<?xml version="1.0" encoding="UTF - 8" ?><gpx version="1.1"><trkpt lat="52" lon="13"></trkpt></gpx>';
  const xmlParser = new DOMParser();
  const mockGetIConnectionDefault: Promise<IConnectionDefault> = Promise.resolve({
    statusCode: 200,
    data: xmlParser.parseFromString(responseString, "text/xml")
  } as IConnectionDefault);

  it("renders (without state component)", () => {
    jest.spyOn(FetchXml, "default").mockImplementationOnce(() => mockGetIConnectionDefault);
    const component = render(<DetailViewGpx></DetailViewGpx>);
    expect(component).toBeTruthy();
    component.unmount();
  });

  describe("with Context", () => {
    it("renders with example GPX (very short one)", async () => {
      const spyGet = jest
        .spyOn(FetchXml, "default")
        .mockImplementationOnce(() => mockGetIConnectionDefault);

      const polylineSpy = jest.spyOn(L, "polyline").mockImplementationOnce(() => {
        return {
          addTo: jest.fn()
        } as unknown as L.Polyline;
      });

      // https://stackoverflow.com/questions/43694975/jest-enzyme-using-mount-document-getelementbyid-returns-null-on-componen
      const div = document.createElement("div");
      (window as any).domNode = div;
      document.body.appendChild(div);

      const gpx = render(<DetailViewGpx></DetailViewGpx>);

      expect(polylineSpy).toHaveBeenCalledTimes(0);

      expect(spyGet).toHaveBeenCalled();

      gpx.unmount();
      // act(() => {
      //   gpx.unmount();
      //   document.body.innerHTML = "";
      //   (window as any).domNode = null;
      // });
    });

    const responseString = `<gpx version="1.1">
        <trkpt lat="52" lon="13"></trkpt>
        <trkpt lat="52" lon="13"></trkpt>
        <trkpt lat="55" lon="13"></trkpt>
      </gpx>`;
    const xmlParser = new DOMParser();

    async function renderAndExpectNoMap(data: XMLDocument | undefined) {
      jest.spyOn(FetchXml, "default").mockReset();
      const spyGet = jest.spyOn(FetchXml, "default").mockImplementationOnce(() =>
        Promise.resolve({
          statusCode: 200,
          data
        } as IConnectionDefault)
      );
      const spyMap = jest.spyOn(L, "map").mockClear();

      const gpx = render(<DetailViewGpx></DetailViewGpx>);
      await waitFor(() => expect(spyGet).toHaveBeenCalled());
      // wait until loading is finished (preloader removed) so updateMap has run
      await waitFor(() => expect(document.querySelector(".preloader")).toBeNull());

      expect(spyMap).not.toHaveBeenCalled();
      gpx.unmount();
    }

    it("does not create a map when the response has no data", async () => {
      await renderAndExpectNoMap(undefined);
    });

    it("does not create a map when the gpx has no track points", async () => {
      await renderAndExpectNoMap(
        xmlParser.parseFromString('<gpx version="1.1"></gpx>', "text/xml")
      );
    });

    it("does not create a map when the gpx has only two track points", async () => {
      await renderAndExpectNoMap(
        xmlParser.parseFromString(
          '<gpx version="1.1"><trkpt lat="52" lon="13"></trkpt><trkpt lat="53" lon="13"></trkpt></gpx>',
          "text/xml"
        )
      );
    });

    it("draws one line per track segment", async () => {
      const multiSegment = `<gpx version="1.1"><trk>
        <trkseg><trkpt lat="52" lon="13"></trkpt><trkpt lat="52.1" lon="13"></trkpt></trkseg>
        <trkseg><trkpt lat="53" lon="14"></trkpt><trkpt lat="53.1" lon="14"></trkpt></trkseg>
      </trk></gpx>`;
      const response: Promise<IConnectionDefault> = Promise.resolve({
        statusCode: 200,
        data: xmlParser.parseFromString(multiSegment, "text/xml")
      } as IConnectionDefault);

      jest.spyOn(FetchXml, "default").mockReset();
      const spyGet = jest.spyOn(FetchXml, "default").mockImplementationOnce(() => response);

      const div = document.createElement("div");
      (window as unknown as { domNode: HTMLDivElement }).domNode = div;
      document.body.appendChild(div);

      jest.spyOn(L, "map").mockImplementationOnce(() => {
        return {
          ...(new MapMock("", {}) as unknown as L.Map),
          dragging: { disable: jest.fn() },
          touchZoom: { disable: jest.fn() },
          doubleClickZoom: { disable: jest.fn() },
          scrollWheelZoom: { disable: jest.fn() },
          boxZoom: { disable: jest.fn() },
          keyboard: { disable: jest.fn() },
          tapHold: { disable: jest.fn() }
        } as unknown as L.Map;
      });

      const polylineSpy = jest.spyOn(L, "polyline").mockImplementationOnce(() => {
        return { addTo: jest.fn() } as unknown as L.Polyline;
      });

      const gpx = render(<DetailViewGpx></DetailViewGpx>);
      await waitFor(() => expect(spyGet).toHaveBeenCalled());

      expect(polylineSpy).toHaveBeenCalledTimes(1);
      expect(polylineSpy.mock.calls[0][0]).toEqual([
        [
          [52, 13],
          [52.1, 13]
        ],
        [
          [53, 14],
          [53.1, 14]
        ]
      ]);

      gpx.unmount();
    });

    it("renders with example GPX", async () => {
      const mockGetIConnectionDefault: Promise<IConnectionDefault> = Promise.resolve({
        statusCode: 200,
        data: xmlParser.parseFromString(responseString, "text/xml")
      } as IConnectionDefault);

      jest.spyOn(FetchXml, "default").mockReset();

      const spyGet = jest
        .spyOn(FetchXml, "default")
        .mockImplementationOnce(() => mockGetIConnectionDefault);

      // https://stackoverflow.com/questions/43694975/jest-enzyme-using-mount-document-getelementbyid-returns-null-on-componen
      const div = document.createElement("div");
      (window as unknown as { domNode: HTMLDivElement }).domNode = div;
      document.body.appendChild(div);

      const spyMap = jest.spyOn(L, "map").mockImplementationOnce(() => {
        return {
          ...(new MapMock("", {}) as unknown as L.Map),
          dragging: { disable: jest.fn() },
          touchZoom: { disable: jest.fn() },
          doubleClickZoom: { disable: jest.fn() },
          scrollWheelZoom: { disable: jest.fn() },
          boxZoom: { disable: jest.fn() },
          keyboard: { disable: jest.fn() },
          tapHold: { disable: jest.fn() }
        } as unknown as L.Map;
      });

      const polylineSpy = jest.spyOn(L, "polyline").mockImplementationOnce(() => {
        return {
          addTo: jest.fn()
        } as unknown as L.Polyline;
      });

      // attachTo: (window as any).domNode
      const gpx = render(<DetailViewGpx></DetailViewGpx>);

      await waitFor(() => expect(spyGet).toHaveBeenCalled());

      expect(spyMap).toHaveBeenCalled();
      expect(polylineSpy).toHaveBeenCalled();

      gpx.unmount();
    });

    it("[gpx] zoom in", async () => {
      const mockGetIConnectionDefault: Promise<IConnectionDefault> = Promise.resolve({
        statusCode: 200,
        data: xmlParser.parseFromString(responseString, "text/xml")
      } as IConnectionDefault);
      const spyGet = jest
        .spyOn(FetchXml, "default")
        .mockReset()
        .mockImplementationOnce(() => mockGetIConnectionDefault);

      // // https://stackoverflow.com/questions/43694975/jest-enzyme-using-mount-document-getelementbyid-returns-null-on-componen
      // const div = document.createElement("div");
      // (window as any).domNode = div;
      // document.body.appendChild(div);

      const zoomIn = jest.fn();
      const enable = jest.fn();

      const spyMap = jest.spyOn(L, "map").mockImplementationOnce(() => {
        return {
          ...(new MapMock("", {}) as unknown as L.Map),
          dragging: { disable: jest.fn(), enable },
          touchZoom: { disable: jest.fn(), enable: jest.fn() },
          doubleClickZoom: { disable: jest.fn(), enable: jest.fn() },
          scrollWheelZoom: { disable: jest.fn() },
          boxZoom: { disable: jest.fn() },
          keyboard: { disable: jest.fn() },
          tapHold: { disable: jest.fn() },
          zoomIn
        } as unknown as L.Map;
      });

      const polylineSpy = jest.spyOn(L, "polyline").mockImplementationOnce(() => {
        return {
          addTo: jest.fn()
        } as unknown as L.Polyline;
      });

      const gpx = render(<DetailViewGpx></DetailViewGpx>);

      expect(spyGet).toHaveBeenCalled();
      expect(spyGet).toHaveBeenCalledTimes(1);

      // expect(spyMap).toHaveBeenCalled();
      await waitFor(() => expect(spyMap).toHaveBeenCalled());
      expect(polylineSpy).toHaveBeenCalled();

      const zoom_in = screen.queryByTestId("zoom_in");
      act(() => {
        zoom_in?.click();
      });

      expect(zoomIn).toHaveBeenCalled();
      expect(enable).toHaveBeenCalled();

      gpx.unmount();
      expect(spyGet).toHaveBeenCalledTimes(1);
    });

    it("[detail view gpx] - zoom out 1", async () => {
      const mockGetIConnectionDefault: Promise<IConnectionDefault> = Promise.resolve({
        statusCode: 200,
        data: xmlParser.parseFromString(responseString, "text/xml")
      } as IConnectionDefault);
      const spyGet = jest
        .spyOn(FetchXml, "default")
        .mockReset()
        .mockImplementationOnce(() => mockGetIConnectionDefault);

      // https://stackoverflow.com/questions/43694975/jest-enzyme-using-mount-document-getelementbyid-returns-null-on-componen
      const div = document.createElement("div");
      (window as any).domNode = div;
      document.body.appendChild(div);

      const zoomOut = jest.fn();
      const enable = jest.fn();

      const spyMap = jest.spyOn(L, "map").mockImplementationOnce(() => {
        return {
          ...(new MapMock("", {}) as unknown as L.Map),
          dragging: { disable: jest.fn(), enable },
          touchZoom: { disable: jest.fn(), enable: jest.fn() },
          doubleClickZoom: { disable: jest.fn(), enable: jest.fn() },
          scrollWheelZoom: { disable: jest.fn() },
          boxZoom: { disable: jest.fn() },
          keyboard: { disable: jest.fn() },
          tapHold: { disable: jest.fn() },
          zoomOut
        } as unknown as L.Map;
      });

      const polylineSpy = jest.spyOn(L, "polyline").mockImplementationOnce(() => {
        return {
          addTo: jest.fn()
        } as unknown as L.Polyline;
      });

      const gpx = render(<DetailViewGpx></DetailViewGpx>);

      expect(spyGet).toHaveBeenCalled();
      expect(spyGet).toHaveBeenCalledTimes(1);

      await waitFor(() => expect(spyMap).toHaveBeenCalled());
      expect(polylineSpy).toHaveBeenCalled();

      const zoom_out = screen.queryByTestId("zoom_out");

      // add await
      await act(() => {
        zoom_out?.click();
      });

      expect(zoomOut).toHaveBeenCalled();
      expect(enable).toHaveBeenCalled();

      gpx.unmount();
      expect(spyGet).toHaveBeenCalledTimes(1);
    });

    it("zoom out 2", async () => {
      const mockGetIConnectionDefault: Promise<IConnectionDefault> = Promise.resolve({
        statusCode: 200,
        data: xmlParser.parseFromString(responseString, "text/xml")
      } as IConnectionDefault);

      jest.spyOn(FetchXml, "default").mockClear();

      jest
        .spyOn(FetchXml, "default")
        .mockImplementationOnce(() => mockGetIConnectionDefault)
        .mockImplementationOnce(() => mockGetIConnectionDefault)
        .mockImplementationOnce(() => mockGetIConnectionDefault)
        .mockImplementationOnce(() => mockGetIConnectionDefault)
        .mockImplementationOnce(() => mockGetIConnectionDefault);

      // https://stackoverflow.com/questions/43694975/jest-enzyme-using-mount-document-getelementbyid-returns-null-on-componen
      // const div = document.createElement("div");
      // (window as any).domNode = div;
      // document.body.appendChild(div);

      const zoomOut = jest.fn();
      const enable = jest.fn();
      const disable = jest.fn();

      const spyMap = jest.spyOn(L, "map").mockImplementationOnce(() => {
        return {
          ...(new MapMock("", {}) as unknown as L.Map),
          dragging: { disable, enable },
          touchZoom: { disable: jest.fn() },
          doubleClickZoom: { disable: jest.fn() },
          scrollWheelZoom: { disable: jest.fn() },
          boxZoom: { disable: jest.fn() },
          keyboard: { disable: jest.fn() },
          tapHold: { disable: jest.fn() },
          zoomOut
        } as unknown as L.Map;
      });

      jest.spyOn(L, "polyline").mockImplementationOnce(() => {
        return {
          addTo: jest.fn()
        } as unknown as L.Polyline;
      });

      //attachTo: (window as any).domNode
      const gpx = render(<DetailViewGpx></DetailViewGpx>);

      // need to await before the maps are added
      await waitFor(() => expect(spyMap).toHaveBeenCalled());

      // Enable first
      const button = screen.queryByTestId("lock") as HTMLButtonElement;
      act(() => {
        button.click();
      });

      expect(enable).toHaveBeenCalled();

      // And disable afterwards
      const button2 = screen.queryByTestId("lock") as HTMLButtonElement;

      act(() => {
        button2.click();
      });

      expect(disable).toHaveBeenCalled();

      gpx.unmount();
    });

    it("current location", async () => {
      const mockGetIConnectionDefault: Promise<IConnectionDefault> = Promise.resolve({
        statusCode: 200,
        data: xmlParser.parseFromString(responseString, "text/xml")
      } as IConnectionDefault);

      jest.spyOn(FetchXml, "default").mockImplementationOnce(() => mockGetIConnectionDefault);

      // https://stackoverflow.com/questions/43694975/jest-enzyme-using-mount-document-getelementbyid-returns-null-on-componen
      const div = document.createElement("div");
      (window as unknown as { domNode: HTMLDivElement }).domNode = div;
      document.body.appendChild(div);

      const setViewSpy = jest.fn();
      const lMapMock = () => {
        return {
          ...(new MapMock("", {}) as unknown as L.Map),
          dragging: { disable: jest.fn(), enable: jest.fn() },
          touchZoom: { disable: jest.fn(), enable: jest.fn() },
          doubleClickZoom: { disable: jest.fn(), enable: jest.fn() },
          scrollWheelZoom: { disable: jest.fn() },
          boxZoom: { disable: jest.fn() },
          keyboard: { disable: jest.fn() },
          tapHold: { disable: jest.fn() },
          setView: setViewSpy
        } as unknown as L.Map;
      };
      const spyMap = jest.spyOn(L, "map").mockImplementationOnce(lMapMock);

      jest.spyOn(L, "polyline").mockImplementationOnce(() => {
        return {
          addTo: jest.fn()
        } as unknown as L.Polyline;
      });

      const locationButton = (input: CurrentLocationButtonPropTypes) => {
        return (
          <button
            id="current-location"
            data-test="current-location-button"
            onClick={() => {
              if (!input.callback) return;
              input.callback({ longitude: 1, latitude: 1 } as Coordinates);
            }}
          ></button>
        );
      };
      const currentLocationButtonSpy = jest
        .spyOn(CurrentLocationButton, "default")
        .mockImplementationOnce(locationButton)
        .mockImplementationOnce(locationButton)
        .mockImplementationOnce(locationButton)
        .mockImplementationOnce(locationButton);

      const gpx = render(<DetailViewGpx></DetailViewGpx>);

      // need to await before the maps are added
      await waitFor(() => expect(spyMap).toHaveBeenCalled());

      const button = screen.queryByTestId("current-location-button") as HTMLButtonElement;
      expect(button).toBeTruthy();
      await button.click();

      expect(currentLocationButtonSpy).toHaveBeenCalled();
      expect(setViewSpy).toHaveBeenCalled();
      expect(setViewSpy).toHaveBeenCalledWith(new L.LatLng(1, 1), 15, {
        animate: true
      });

      act(() => {
        gpx.unmount();
      });
    });
  });

  const LeafletMock: any = jest.genMockFromModule("leaflet") as unknown as typeof L;

  class MapMock extends LeafletMock.Map {
    constructor(_id: any, options: any = {}) {
      super();
      Object.assign(this, L.Evented.prototype);

      options = { ...L.Map.prototype.options, ...options };

      if (options.bounds) {
        this.fitBounds(options.bounds, options.boundsOptions);
      }

      if (options.maxBounds) {
        this.setMaxBounds(options.maxBounds);
      }

      if (options.center && options.zoom !== undefined) {
        this.setView(L.latLng(options.center), options.zoom);
      }
    }

    _limitZoom(zoom: any) {
      return Math.max(0, Math.min(0, zoom));
    }

    // eslint-disable-next-line @typescript-eslint/no-unused-vars
    _resetView(_center: any, _zoom: any) {}

    // eslint-disable-next-line @typescript-eslint/no-unused-vars
    fitBounds(_bounds: any, _options: any) {}

    getBounds() {}

    getCenter() {}

    getMaxZoom() {}

    getMinZoom() {}

    getZoom() {}

    // eslint-disable-next-line @typescript-eslint/no-unused-vars
    setMaxBounds(_bounds: any) {}

    // eslint-disable-next-line @typescript-eslint/no-unused-vars
    setView(_center: any, _zoom: any) {}

    setZoom(zoom: any) {
      return this.setView(this.getCenter(), zoom);
    }
  }
});

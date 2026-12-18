import { fireEvent, render, screen, waitFor } from "@testing-library/react";
import PreferencesTenantsFolders from "./preferences-tenants-folders";

const json = (status: number, body: unknown) => new Response(JSON.stringify(body), { status });

const folders = {
  storageFolder: "/data/acme/storage",
  thumbnailTempFolder: "/data/acme/thumbs",
  tempFolder: "/data/acme/temp",
  isExplicit: true
};

const mockFetch = (putStatus = 200) =>
  jest.spyOn(globalThis, "fetch").mockImplementation((_input, init) => {
    if ((init?.method ?? "GET") === "GET") return Promise.resolve(json(200, folders));
    return Promise.resolve(json(putStatus, {}));
  });

const putCalls = (spy: jest.SpyInstance) => spy.mock.calls.filter(([, i]) => i?.method === "put");

describe("PreferencesTenantsFolders", () => {
  afterEach(() => jest.restoreAllMocks());

  it("loads the folders in use and saves the changed ones after confirming", async () => {
    const spy = mockFetch();
    jest.spyOn(globalThis, "confirm").mockReturnValue(true);
    render(<PreferencesTenantsFolders tenantId="acme" />);

    await waitFor(() =>
      expect(screen.getByTestId("preferences-tenant-folder-storage")).toHaveProperty(
        "value",
        "/data/acme/storage"
      )
    );
    fireEvent.change(screen.getByTestId("preferences-tenant-folder-storage"), {
      target: { value: " /data/new " }
    });
    fireEvent.click(screen.getByTestId("preferences-tenant-folders-save"));

    await waitFor(() => expect(putCalls(spy)).toHaveLength(1));
    const [url, init] = putCalls(spy)[0];
    expect(url).toContain("/api/tenants/acme/folders");
    expect(JSON.parse(init.body)).toEqual({
      storageFolder: "/data/new",
      thumbnailTempFolder: "/data/acme/thumbs",
      tempFolder: "/data/acme/temp"
    });
    await waitFor(() =>
      expect(screen.getByTestId("preferences-tenant-folders-message")).toBeTruthy()
    );
  });

  it("does not save when the confirmation is declined", async () => {
    const spy = mockFetch();
    jest.spyOn(globalThis, "confirm").mockReturnValue(false);
    render(<PreferencesTenantsFolders tenantId="acme" />);
    await waitFor(() =>
      expect(screen.getByTestId("preferences-tenant-folders-save")).toHaveProperty(
        "disabled",
        false
      )
    );

    fireEvent.click(screen.getByTestId("preferences-tenant-folders-save"));

    expect(putCalls(spy)).toHaveLength(0);
  });

  it("shows a warning when the API refuses the folders (400)", async () => {
    mockFetch(400);
    jest.spyOn(globalThis, "confirm").mockReturnValue(true);
    render(<PreferencesTenantsFolders tenantId="acme" />);
    await waitFor(() =>
      expect(screen.getByTestId("preferences-tenant-folders-save")).toHaveProperty(
        "disabled",
        false
      )
    );

    fireEvent.click(screen.getByTestId("preferences-tenant-folders-save"));

    await waitFor(() =>
      expect(screen.getByTestId("preferences-tenant-folders-message").className).toContain(
        "warning-box"
      )
    );
  });
});

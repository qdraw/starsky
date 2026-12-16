import { fireEvent, render, screen, waitFor } from "@testing-library/react";
import { ITenantListItem } from "../../../interfaces/ITenants";
import * as ScaleModule from "../../../shared/scale-image-to-blob";
import PreferencesTenantsImage from "./preferences-tenants-image";

const tenant = (hasImage: boolean): ITenantListItem => ({
  tenantId: "test",
  displayName: "Test",
  roleCode: "Administrator",
  hasImage
});

const json = (status: number) => new Response(JSON.stringify({}), { status });

const chooseFile = () =>
  fireEvent.change(screen.getByTestId("preferences-tenant-image-file"), {
    target: { files: [new File(["x"], "logo.png", { type: "image/png" })] }
  });

describe("PreferencesTenantsImage", () => {
  afterEach(() => jest.restoreAllMocks());

  it("uploads the scaled picture", async () => {
    const blob = new Blob(["png"], { type: "image/png" });
    jest.spyOn(ScaleModule, "ScaleImageToBlob").mockResolvedValue(blob);
    const fetchSpy = jest.spyOn(globalThis, "fetch").mockResolvedValue(json(200));
    render(<PreferencesTenantsImage tenant={tenant(false)} />);

    chooseFile();

    await waitFor(() => expect(screen.getByTestId("preferences-tenant-image-remove")).toBeTruthy());
    const [url, init] = fetchSpy.mock.calls.find(([, i]) => i?.method === "put")!;
    expect(String(url)).toContain("/api/tenants/image");
    expect(init?.body).toBe(blob);
    expect(screen.getByTestId("tenant-avatar-test").querySelector("img")).toBeTruthy();
  });

  it("shows a warning when the picture can not be scaled", async () => {
    jest.spyOn(ScaleModule, "ScaleImageToBlob").mockResolvedValue(null);
    const fetchSpy = jest.spyOn(globalThis, "fetch");
    render(<PreferencesTenantsImage tenant={tenant(false)} />);

    chooseFile();

    await screen.findByTestId("preferences-tenant-image-warning");
    expect(fetchSpy).not.toHaveBeenCalled();
  });

  it("shows a warning when the server refuses the picture", async () => {
    jest
      .spyOn(ScaleModule, "ScaleImageToBlob")
      .mockResolvedValue(new Blob(["png"], { type: "image/png" }));
    jest.spyOn(globalThis, "fetch").mockResolvedValue(json(400));
    render(<PreferencesTenantsImage tenant={tenant(false)} />);

    chooseFile();

    await screen.findByTestId("preferences-tenant-image-warning");
    expect(screen.queryByTestId("preferences-tenant-image-remove")).toBeNull();
  });

  it("removes the picture", async () => {
    const fetchSpy = jest.spyOn(globalThis, "fetch").mockResolvedValue(json(200));
    render(<PreferencesTenantsImage tenant={tenant(true)} />);

    fireEvent.click(screen.getByTestId("preferences-tenant-image-remove"));

    await waitFor(() => expect(screen.queryByTestId("preferences-tenant-image-remove")).toBeNull());
    expect(fetchSpy.mock.calls.some(([, i]) => i?.method === "delete")).toBe(true);
  });

  it("ignores an empty choice and opens the file dialog on the button", () => {
    render(<PreferencesTenantsImage tenant={tenant(false)} />);
    const input = screen.getByTestId("preferences-tenant-image-file") as HTMLInputElement;
    const click = jest.spyOn(input, "click").mockImplementation(() => {});

    fireEvent.click(screen.getByTestId("preferences-tenant-image-choose"));
    fireEvent.change(input, { target: { files: [] } });

    expect(click).toHaveBeenCalled();
    expect(screen.queryByTestId("preferences-tenant-image-warning")).toBeNull();
  });
});

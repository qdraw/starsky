import { render, screen } from "@testing-library/react";
import TenantAvatar from "./tenant-avatar";

describe("TenantAvatar", () => {
  it("shows the first letter without a picture", () => {
    render(<TenantAvatar tenant={{ tenantId: "acme", displayName: "acme", roleCode: "User" }} />);
    expect(screen.getByTestId("tenant-avatar-acme").textContent).toBe("A");
  });

  it("shows the picture, with a version after a change", () => {
    render(
      <TenantAvatar
        version={5}
        tenant={{ tenantId: "acme", displayName: "acme", roleCode: "User", hasImage: true }}
      />
    );
    expect(screen.getByTestId("tenant-avatar-acme").querySelector("img")?.getAttribute("src")).toBe(
      "/starsky/api/tenants/acme/image?v=5"
    );
  });
});

import { checkIfExistAndCreate } from "e2e/helpers/create-directory-helper.cy";
import { deleteTestFiles } from "e2e/helpers/delete-test-files-helper.cy";
import { envName, envFolder } from "../../support/commands";
import configFile from "./config.json";
const config = configFile[envFolder][envName];

describe("Live Photo (85)", () => {
  beforeEach("Check some config settings and do them before each test", () => {
    if (!config.isEnabled) {
      return false;
    }

    // also clears the remembered Live/Loop mode, so every test starts on Live
    cy.resetStorage();
    cy.sendAuthenticationHeader();
  });

  // A still and a .mov with the same base name in the same folder form a Live Photo
  const fileNameJpg = "live-photo-e2e.jpg";
  const fileNameMov = "live-photo-e2e.mov";
  const filePathJpg = `/starsky-end2end-test/${fileNameJpg}`;
  const filePathMov = `/starsky-end2end-test/${fileNameMov}`;
  const modeStorageName = "livePhotoMode";

  function waitUntilBothIndexed(index: number, max: number = 10) {
    cy.request({
      url: config.urlApiCollectionsFalse,
      method: "GET",
      headers: { "Content-Type": "text/plain" },
      // the folder can still be missing right after it is created
      failOnStatusCode: false,
    }).then((response) => {
      const items: Array<{ filePath: string }> = response.body?.fileIndexItems ?? [];
      // check the specific files, other suites may leave files behind
      const hasJpg = items.some((i) => i.filePath === filePathJpg);
      const hasMov = items.some((i) => i.filePath === filePathMov);
      if (hasJpg && hasMov) return;
      cy.wait(1500);
      index++;
      if (index < max) {
        waitUntilBothIndexed(index, max);
      } else {
        expect(hasJpg && hasMov, "both jpg and mov should be indexed before proceeding").to.eq(
          true
        );
      }
    });
  }

  /** Polls the detail view api until the backend reports the paired video */
  function waitUntilPaired(index: number, max: number = 10) {
    cy.request({
      url: `/starsky/api/index?f=${filePathJpg}`,
      method: "GET",
      headers: { "Content-Type": "text/plain" },
      failOnStatusCode: false,
    }).then((response) => {
      if (response.status === 200 && response.body.livePhotoVideoPath === filePathMov) return;
      cy.wait(1500);
      index++;
      if (index < max) {
        waitUntilPaired(index, max);
      } else {
        expect(response.body.livePhotoVideoPath, "backend pairs the jpg with the mov").to.eq(
          filePathMov
        );
      }
    });
  }

  // other specs or an earlier failure can leave the folder without the pair
  function ensurePairIndexed() {
    checkIfExistAndCreate(config);
    cy.request({
      url: config.urlApiCollectionsFalse,
      method: "GET",
      headers: { "Content-Type": "text/plain" },
      failOnStatusCode: false,
    }).then((response) => {
      const items: Array<{ filePath: string }> = response.body?.fileIndexItems ?? [];
      if (!items.some((i) => i.filePath === filePathJpg)) {
        cy.fileRequest(fileNameJpg, "/starsky-end2end-test", "image/jpeg");
      }
      if (!items.some((i) => i.filePath === filePathMov)) {
        cy.fileRequest(fileNameMov, "/starsky-end2end-test", "video/quicktime");
      }
      waitUntilBothIndexed(0);
      waitUntilPaired(0);
    });
  }

  function visitLivePhoto() {
    ensurePairIndexed();
    cy.visit(`${config.url}/${fileNameJpg}`);
    cy.get("[data-test=live-photo-badge]", { timeout: 15000 }).should("be.visible");
  }

  /** Asserts the stored mode, retried because the click handler runs after the DOM update */
  function shouldHaveStoredMode(mode: string | null) {
    cy.window().should((win) => {
      expect(win.localStorage.getItem(modeStorageName)).to.eq(mode);
    });
  }

  it("Upload jpg + mov with the same base name (85)", () => {
    if (!config.isEnabled) return;

    checkIfExistAndCreate(config);
    cy.fileRequest(fileNameJpg, "/starsky-end2end-test", "image/jpeg");
    cy.fileRequest(fileNameMov, "/starsky-end2end-test", "video/quicktime");

    waitUntilBothIndexed(0);
  });

  it("The backend reports the mov as the video of the jpg (85)", () => {
    if (!config.isEnabled) return;

    ensurePairIndexed();
    cy.request(`/starsky/api/index?f=${filePathJpg}`).then((response) => {
      expect(response.status).to.eq(200);
      expect(response.body.livePhotoVideoPath).to.eq(filePathMov);
    });
  });

  it("Detail view: shows the Live Photo badge and preloads the video hidden (85)", () => {
    if (!config.isEnabled) return;

    visitLivePhoto();

    cy.get("[data-test=live-photo-menu]").should("not.exist");
    cy.get("[data-test=live-photo-video]")
      .should("have.attr", "preload", "auto")
      .and("have.attr", "src")
      .and("contain", filePathMov);
    // only shown while it plays
    cy.get("[data-test=live-photo-video]").should("not.have.class", "live-photo-video--playing");
  });

  it("Detail view: focusing the badge starts the video, leaving it stops it (85)", () => {
    if (!config.isEnabled) return;

    visitLivePhoto();

    // whether the browser can decode the mov depends on its codecs (Electron has no h264),
    // so check that playback is requested instead of that it succeeds
    cy.get("[data-test=live-photo-video]").then(($video) => {
      cy.spy($video[0] as unknown as HTMLVideoElement, "play").as("play");
    });

    cy.get("[data-test=live-photo-badge]").focus();
    cy.get("@play").should("have.been.called");

    cy.get("[data-test=live-photo-badge]").blur();
    cy.get("[data-test=live-photo-video]").should("not.have.class", "live-photo-video--playing");
  });

  it("Detail view: the menu offers Live and Loop, Live is checked by default (85)", () => {
    if (!config.isEnabled) return;

    visitLivePhoto();

    cy.get("[data-test=live-photo-badge]").click();
    cy.get("[data-test=live-photo-menu]").should("be.visible");
    cy.get("[data-test=live-photo-mode-live]").should("have.attr", "aria-checked", "true");
    cy.get("[data-test=live-photo-mode-loop]").should("have.attr", "aria-checked", "false");
  });

  it("Detail view: choosing Loop repeats the video and survives a reload (85)", () => {
    if (!config.isEnabled) return;

    visitLivePhoto();
    cy.get("[data-test=live-photo-video]").should("have.prop", "loop", false);

    cy.get("[data-test=live-photo-badge]").click();
    cy.get("[data-test=live-photo-mode-loop]").click();

    cy.get("[data-test=live-photo-menu]").should("not.exist");
    cy.get("[data-test=live-photo-video]").should("have.prop", "loop", true);
    shouldHaveStoredMode("loop");

    cy.then(() => {
      sessionStorage.clear();
    });
    cy.reload();

    cy.get("[data-test=live-photo-badge]", { timeout: 15000 }).should("be.visible");
    cy.get("[data-test=live-photo-video]").should("have.prop", "loop", true);
    cy.get("[data-test=live-photo-badge]").click();
    cy.get("[data-test=live-photo-mode-loop]").should("have.attr", "aria-checked", "true");
  });

  it("Detail view: choosing Live in the menu goes back to playing once (85)", () => {
    if (!config.isEnabled) return;

    visitLivePhoto();

    cy.get("[data-test=live-photo-badge]").click();
    cy.get("[data-test=live-photo-mode-loop]").click();
    shouldHaveStoredMode("loop");

    cy.get("[data-test=live-photo-badge]").click();
    cy.get("[data-test=live-photo-mode-live]").click();

    cy.get("[data-test=live-photo-video]").should("have.prop", "loop", false);
    shouldHaveStoredMode("live");
  });

  it("Detail view: Escape sets Loop back to Live (85)", () => {
    if (!config.isEnabled) return;

    visitLivePhoto();

    cy.get("[data-test=live-photo-badge]").click();
    cy.get("[data-test=live-photo-mode-loop]").click();
    shouldHaveStoredMode("loop");

    // Escape also leaves the detail view
    cy.get("body").type("{esc}");

    shouldHaveStoredMode("live");
  });

  it("Last item: Clean up afterwards (85)", () => {
    if (!config.isEnabled) return;

    deleteTestFiles(config, [
      filePathJpg,
      filePathMov,
      `/starsky-end2end-test/child_folder/${fileNameJpg}`,
      `/starsky-end2end-test/child_folder/${fileNameMov}`,
    ]);

    // the files are really gone, not only skipped by the delete api
    cy.request({
      url: config.urlApiCollectionsFalse,
      method: "GET",
      headers: { "Content-Type": "text/plain" },
    }).then((response) => {
      const items: Array<{ filePath: string }> = response.body.fileIndexItems ?? [];
      expect(items.some((i) => i.filePath === filePathJpg)).to.eq(false);
      expect(items.some((i) => i.filePath === filePathMov)).to.eq(false);
    });
  });
});

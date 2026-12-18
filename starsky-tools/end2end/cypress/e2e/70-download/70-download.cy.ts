import { checkIfExistAndCreate } from "e2e/helpers/create-directory-helper.cy";
import { envName, envFolder } from "../../support/commands";
import configFile from "./config.json";
const config = configFile[envFolder][envName];

describe("Download files (70)", () => {
  beforeEach("Check some config settings and do them before each test", () => {
    if (!config.isEnabled) {
      return false;
    }

    cy.resetStorage();
    cy.sendAuthenticationHeader();
  });

  const fileName1 = "20200822_111408.jpg";
  const fileName2 = "20200822_112430.jpg";
  const fileName3 = "20200822_134151.jpg";
  const filePath1 = `/starsky-end2end-test/${fileName1}`;
  const filePath2 = `/starsky-end2end-test/${fileName2}`;
  const filePath3 = `/starsky-end2end-test/${fileName3}`;

  it("Upload files needed for download tests (70)", () => {
    if (!config.isEnabled) return;

    checkIfExistAndCreate(config);

    // leftovers of other suites (e.g. 60 moves these same files into child_folder) are
    // detected as duplicates by hash, so the upload would be skipped and never show in the root
    cy.request({
      failOnStatusCode: false,
      method: "DELETE",
      url: "/starsky/api/delete",
      qs: {
        f: [filePath1, filePath2, filePath3]
          .flatMap((fp) => [fp, fp.replace("/starsky-end2end-test/", "/starsky-end2end-test/child_folder/")])
          .join(";"),
      },
    });

    cy.fileRequest(fileName1, "/starsky-end2end-test", "image/jpeg");
    cy.fileRequest(fileName2, "/starsky-end2end-test", "image/jpeg");
    cy.fileRequest(fileName3, "/starsky-end2end-test", "image/jpeg");

    waitUntilUploaded(0);
  });

  function waitUntilUploaded(index: number, max: number = 10) {
    cy.request({
      url: config.urlApiCollectionsFalse,
      method: "GET",
      headers: { "Content-Type": "text/plain" },
    }).then((response) => {
      expect(response.status).to.eq(200);
      const items: Array<{ filePath: string }> = response.body.fileIndexItems ?? [];
      // check the specific files, other suites may leave files behind
      if ([filePath1, filePath2, filePath3].every((fp) => items.some((i) => i.filePath === fp))) {
        return;
      }
      cy.wait(1500);
      index++;
      // fail here instead of silently continuing; later tests then fail with a vague message
      expect(index, "uploaded files are indexed in the root folder").to.be.lessThan(max);
      waitUntilUploaded(index, max);
    });
  }

  it("Single-file download API returns the original image (70)", () => {
    if (!config.isEnabled) return;

    cy.request({
      url: `${config.downloadPhotoApi}?f=${filePath1}&isThumbnail=false&cache=false`,
      method: "GET",
    }).then((response) => {
      expect(response.status).to.eq(200);
      expect(response.headers["content-type"]).to.match(/image\/jpeg/i);
    });
  });

  it("Download modal opens from detail view and exposes original-file link (70)", () => {
    if (!config.isEnabled) return;

    cy.visit(`${config.url}/${fileName1}`);

    cy.get(".item.item--more").click();
    cy.get("[data-test=menu-context]").should("be.visible");
    cy.get("[data-test=download]").click();

    // the modal wrapper itself has no height (its content is positioned out of flow), which Cypress 16's
    // visibility check no longer counts as visible, so assert on the content inside it
    cy.get("#detailview-export-modal .modal.content--text").should("be.visible");

    cy.get("[data-test=original]").then(($link) => {
      const href = $link.attr("href") ?? "";
      expect(href).to.include(config.downloadPhotoApi);
      expect(href).to.include("isThumbnail=false");
    });
  });

  it("Multi-file export: create-zip returns a zip hash (70)", () => {
    if (!config.isEnabled) return;

    cy.request({
      url: `${config.exportCreateZipApi}?f=${filePath1};${filePath2};${filePath3}&collections=false&thumbnail=false`,
      method: "POST",
    }).then((createResponse) => {
      expect(createResponse.status).to.eq(200);
      const zipHash = createResponse.body;
      expect(zipHash).to.be.a("string");
      expect(zipHash.length).to.be.greaterThan(0);

      pollUntilZipReady(zipHash, 0);
    });
  });

  function pollUntilZipReady(zipHash: string, index: number, max: number = 15) {
    cy.request({
      url: `${config.exportZipApi}/${zipHash}.zip?json=true`,
      method: "GET",
      failOnStatusCode: false,
    }).then((statusResponse) => {
      if (statusResponse.status === 200) {
        expect(statusResponse.body).to.eq("OK");

        cy.request({
          url: `${config.exportZipApi}/${zipHash}.zip`,
          method: "GET",
          encoding: "binary",
        }).then((zipResponse) => {
          expect(zipResponse.status).to.eq(200);
          expect(zipResponse.headers["content-type"]).to.match(/application\/zip/i);
        });
        return;
      }

      cy.wait(1500);
      index++;
      if (index < max) pollUntilZipReady(zipHash, index, max);
    });
  }

  // the archive view is served from the index (folder) cache, not the search cache
  function clearListCaches() {
    cy.request({
      method: "POST",
      url: `/api/remove-cache?f=${config.mkdirPath}`,
      failOnStatusCode: false,
    });
    cy.request({ method: "POST", url: config.searchClearCache, failOnStatusCode: false });
  }

  function visitUntilListed(index: number, max: number = 8) {
    cy.visit(config.url);
    // `cy.get("body")` resolves before the list is fetched and rendered, so poll the DOM
    // (without failing) to give the page time before deciding the files are missing
    // the .then timeout must be longer than the poll window below, otherwise Cypress aborts
    // the command (CypressError) before the poll can resolve and the retry loop never runs
    cy.document().then({ timeout: 20000 }, (doc) =>
      new Cypress.Promise<boolean>((resolve) => {
        const started = Date.now();
        const check = () => {
          // before the select-mode toggle there are no buttons, so look at the item containers
          const listed = [filePath1, filePath2].every(
            (fp) => doc.querySelector(`[data-filepath="${fp}"]`) !== null
          );
          if (listed || Date.now() - started > 10000) return resolve(listed);
          setTimeout(check, 250);
        };
        check();
      })
    ).then((listed) => {
      if (listed) return;
      // fail here with a clear message instead of a vague missing-button error later on
      expect(index + 1, `files listed after ${index + 1} visits`).to.be.lessThan(max);
      cy.wait(2000);
      clearListCaches();
      cy.then(() => {
        sessionStorage.clear();
      });
      visitUntilListed(index + 1, max);
    });
  }

  it("Export modal opens from archive view with multiple files selected (70)", () => {
    if (!config.isEnabled) return;

    // the archive list can be served from a stale cache (uploaded after the first listing),
    // so drop the cache and reload until the uploaded files are rendered
    clearListCaches();
    visitUntilListed(0);

    cy.get(".item.item--select", { timeout: 20000 }).click();
    cy.get('[data-test="selected-0"]', { timeout: 20000 }).should("exist");

    // the button can be covered by the thumbnail, so only require existence (same as test 60)
    cy.get(`[data-filepath="${filePath1}"] button`, { timeout: 20000 })
      .should("exist")
      .click({ force: true });
    cy.get('[data-test="selected-1"]', { timeout: 20000 }).should("exist");

    cy.get(`[data-filepath="${filePath2}"] button`, { timeout: 20000 })
      .should("exist")
      .click({ force: true });
    cy.get('[data-test="selected-2"]', { timeout: 20000 }).should("exist");

    cy.get(".item.item--more").click();
    cy.get("[data-test=export]").click();

    // the modal wrapper itself has no height (its content is positioned out of flow), which Cypress 16's
    // visibility check no longer counts as visible, so assert on the content inside it
    cy.get("#detailview-export-modal .modal.content--text").should("be.visible");
  });

  it("Last item: Clean up afterwards (70)", () => {
    if (!config.isEnabled) return;

    const paths = [filePath1, filePath2, filePath3];

    cy.request({
      failOnStatusCode: false,
      method: "DELETE",
      url: "/starsky/api/delete",
      qs: { f: paths.join(";") },
    });
  });
});

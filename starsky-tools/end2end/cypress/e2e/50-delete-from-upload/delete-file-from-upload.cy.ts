import { checkIfExistAndCreate } from "../helpers/create-directory-helper.cy";
import { envName, envFolder } from "../../support/commands";
import configFile from "./config.json";
const config = configFile[envFolder][envName];

describe("Delete file from upload (50)", () => {
  let useSystemTrashBeforeStatus = null;
  beforeEach("Check some config settings and do them before each test", () => {
    // Check if test is enabled for current environment
    if (!config.isEnabled) {
      return false;
    }

    // Reset storage before every new test
    cy.resetStorage();

    cy.sendAuthenticationHeader();

    // disable system trash
    cy.request({
      url: config.apiEnvEndpoint,
      method: "GET",
    }).then((response) => {
      useSystemTrashBeforeStatus = response.body.useSystemTrash;
      cy.request({
        url: config.apiEnvEndpoint,
        method: "POST",
        form: true, // indicates the body should be form urlencoded and sets Content-Type
        body: {
          useSystemTrash: false,
        },
      });
    });
  });

  const fileName2 = "20200822_111408.jpg";
  const fileName1 = "20200822_112430.jpg";
  const fileName3 = "20200822_134151.jpg";
  const fileName4 = "20200822_134151.mp4";

  it("clear cache & upload all files that are needed in background (50)", () => {
    // clean trash
    cy.request({
      failOnStatusCode: false,
      method: "DELETE",
      url: "/starsky/api/delete",
      qs: {
        f: `/starsky-end2end-test/${fileName1};/starsky-end2end-test/${fileName2};/starsky-end2end-test/${fileName3};/starsky-end2end-test/${fileName4}`,
      },
    });
    // sidecar of the video that other suites can leave behind, may not exist
    cy.request({
      failOnStatusCode: false,
      method: "DELETE",
      url: "/starsky/api/delete",
      qs: { f: "/starsky-end2end-test/20200822_134151.xmp" },
    });
    cy.wait(500);

    checkIfExistAndCreate(config);

    cy.fileRequest(fileName4, "/starsky-end2end-test", "image/jpeg");
    cy.fileRequest(fileName1, "/starsky-end2end-test", "image/jpeg");
    cy.fileRequest(fileName2, "/starsky-end2end-test", "image/jpeg");
    cy.fileRequest(fileName3, "/starsky-end2end-test", "image/jpeg");
    waitOnUploadIsDone(0);
  });

  const allFilePaths = [
    `/starsky-end2end-test/${fileName1}`,
    `/starsky-end2end-test/${fileName2}`,
    `/starsky-end2end-test/${fileName3}`,
    `/starsky-end2end-test/${fileName4}`,
  ];

  it(
    "check if upload is done (50)",
    {
      retries: { runMode: 2, openMode: 2 },
    },
    () => {
      cy.request(config.urlApiCollectionsFalse).then((res) => {
        expect(res.status).to.eq(200);
        const items: Array<{ filePath: string }> = res.body.fileIndexItems ?? [];
        for (const fp of allFilePaths) {
          expect(items.some((i) => i.filePath === fp), `${fp} should be indexed`).to.eq(true);
        }
      });
    },
  );

  function waitOnUploadIsDone(index: number, max: number = 10) {
    cy.request({
      url: config.urlApiCollectionsFalse,
      method: "GET",
      headers: {
        "Content-Type": "text/plain",
      },
    }).then((response) => {
      expect(response.status).to.eq(200);
      cy.log(JSON.stringify(response.body.fileIndexItems));

      const items: Array<{ filePath: string }> = response.body.fileIndexItems ?? [];
      const allPresent = allFilePaths.every((fp) => items.some((i) => i.filePath === fp));
      if (allPresent) {
        cy.log("all 4 items indexed, done");
        return;
      }
      cy.wait(1500);
      index++;
      if (index < max) {
        waitOnUploadIsDone(index, max);
      }
    });
  }

  // Check the files of this suite by path: other suites can leave files in this folder
  // and on Windows the list is filled a bit later, so a count of all items is not reliable
  function expectOnlyFile1IsGone(index: number = 0, max: number = 10) {
    cy.request(config.urlApiCollectionsFalse).then((res) => {
      const paths: string[] = (res.body.fileIndexItems ?? []).map(
        (i: { filePath: string }) => i.filePath,
      );
      const ready =
        paths.includes(`/starsky-end2end-test/${fileName2}`) &&
        paths.includes(`/starsky-end2end-test/${fileName3}`) &&
        !paths.includes(`/starsky-end2end-test/${fileName1}`);
      if (!ready && index + 1 < max) {
        cy.wait(1500);
        expectOnlyFile1IsGone(index + 1, max);
        return;
      }
      // the list of paths is in the message to see what is in the index when it fails
      expect(ready, `index of the folder: ${paths.join(", ")}`).to.eq(true);
    });

    cy.get(`.folder > div[data-filepath="/starsky-end2end-test/${fileName2}"]`, {
      timeout: 15000,
    }).should("exist");
    // fileName3 is not checked in the list: with its video and sidecar on Windows the group
    // can be shown by the .xmp, the index check above covers it
    cy.get(`.folder > div[data-filepath="/starsky-end2end-test/${fileName1}"]`).should(
      "not.exist",
    );
  }

  // The tests move files to the trash and back. On Windows a restored file is sometimes not
  // in the list at the start of the next test, so upload what is missing again
  function ensureFilesAreIndexed() {
    cy.request(config.urlApiCollectionsFalse).then((res) => {
      const paths: string[] = (res.body.fileIndexItems ?? []).map(
        (i: { filePath: string }) => i.filePath,
      );
      for (const name of [fileName1, fileName2, fileName3, fileName4]) {
        if (!paths.includes(`/starsky-end2end-test/${name}`)) {
          cy.log(`${name} is missing, upload again`);
          cy.fileRequest(name, "/starsky-end2end-test", "image/jpeg");
        }
      }
    });
    waitOnUploadIsDone(0);
  }

  function waitFileInTrash(index: number, filePath: string, max: number = 15) {
    cy.request({
      url: "/api/search/trash",
      method: "GET",
      headers: {
        "Content-Type": "text/plain",
      },
    }).then((response) => {
      expect(response.status).to.eq(200);
      if (response.body.fileIndexItems.length) {
        cy.log(JSON.stringify(response.body.fileIndexItems));
      }

      for (const item of response.body.fileIndexItems) {
        if (item.filePath === filePath) {
          cy.log("in trash end");
          return;
        }
      }
      cy.wait(1500);
      index++;
      if (index < max) {
        waitFileInTrash(index, filePath, max);
      }
    });
  }

  it("remove first on to trash and undo afterwards (50)", () => {
    if (!config.isEnabled) return;
    cy.visit(config.url);

    cy.get(".item.item--select", { timeout: 20000 }).click();
    cy.get('[data-test="selected-0"]').should("exist");
    cy.get(`[data-filepath="/starsky-end2end-test/${fileName1}"] button`).click();

    cy.intercept("**/api/trash/move-to-trash").as("trash1");
    cy.get(".item.item--more").click();
    cy.get("[data-test=menu-context]").should("be.visible");
    cy.get("[data-test=trash]").click();
    cy.wait("@trash1");

    expectOnlyFile1IsGone();

    waitFileInTrash(0, `/starsky-end2end-test/${fileName1}`);
    cy.visit(config.trash);

    cy.log("view trash");

    cy.get(".item.item--select").click();
    cy.get('[data-test="selected-0"]').should("exist");

    cy.get(`[data-filepath="/starsky-end2end-test/${fileName1}"] button`).click();

    cy.log("next: click more and restore from trash");

    // restore
    cy.intercept("/starsky/api/replace").as("replace");
    cy.get(".item.item--more").click();
    cy.get("[data-test=menu-context]").should("be.visible");
    cy.get("[data-test=restore-from-trash]").click();
    cy.wait("@replace");

    cy.log("next: should be restored");

    // item should be in the trash
    cy.get(`[data-filepath="/starsky-end2end-test/${fileName1}"] button`).should("not.exist");

    // display keys
    cy.window().then((win) => {
      const keys = Object.keys(win.sessionStorage);
      keys.forEach((key) => {
        cy.log(key);
      });
    });

    // remove keys when exists, switching can be so fast that the removal isn't done
    cy.window().then((win) => {
      const keys = Object.keys(win.sessionStorage);
      keys.forEach((key) => {
        if (key.startsWith("starsky")) {
          win.sessionStorage.removeItem(key);
          cy.log("key removed");
        }
      });
    });

    cy.wait(500);
    cy.intercept("/starsky/api/index?f=/starsky-end2end-test").as("e2e_page");
    cy.visit(config.url);
    cy.wait("@e2e_page");

    if (envName === "local") {
      cy.request("/starsky/api/index?f=/starsky-end2end-test").then((res) => {
        cy.log(JSON.stringify(res.body.fileIndexItems.find((p) => p.fileName === fileName1)));
      });
    }

    cy.request("/starsky/api/memory-cache-debug").then((res) => {
      cy.log(JSON.stringify(res.body));
    });

    cy.request("/starsky/api/index?f=/starsky-end2end-test").then((res) => {
      expect(res.status).to.eq(200);
      expect(JSON.stringify(res.body.fileIndexItems.find((p) => p.fileName === fileName1))).contain(
        fileName1,
      );
    });

    cy.get(".folder > div", { timeout: 10000 }).contains(fileName1);
  });

  it("remove item and remove from trash (50)", () => {
    if (!config.isEnabled) return;
    ensureFilesAreIndexed();
    cy.visit(config.url);

    cy.get(".item.item--select").click();
    cy.get('[data-test="selected-0"]').should("exist");
    cy.get(`[data-filepath="/starsky-end2end-test/${fileName1}"] button`).click();

    cy.intercept("**/api/trash/move-to-trash").as("trash2");
    cy.get(".item.item--more").click();
    cy.get("[data-test=menu-context]").should("be.visible");
    cy.get("[data-test=trash]").click();
    cy.wait("@trash2");

    expectOnlyFile1IsGone();

    waitFileInTrash(0, `/starsky-end2end-test/${fileName1}`);
    cy.visit(config.trash);

    cy.get(".item.item--select").click();
    cy.get('[data-test="selected-0"]').should("exist");
    cy.get(`[data-filepath="/starsky-end2end-test/${fileName1}"] button`).click();

    cy.get(".item.item--more").click();
    cy.get("[data-test=menu-context]").should("be.visible");
    cy.get("[data-test=delete]").click();

    // verwijder onmiddelijk
    cy.intercept("/starsky/api/delete").as("delete1");
    cy.get(".modal .btn.btn--default").click();
    cy.wait("@delete1");

    // item should be in the trash
    cy.get(`[data-filepath="/starsky-end2end-test/${fileName1}"] button`).should("not.exist");

    cy.visit(config.url);

    expectOnlyFile1IsGone();
  });

  it("z cleanup trash settings (50)", () => {
    cy.log("cleanup trash settings");
    cy.log(useSystemTrashBeforeStatus);

    cy.request({
      url: config.apiEnvEndpoint,
      method: "POST",
      form: true, // indicates the body should be form urlencoded and sets Content-Type
      body: {
        useSystemTrash: useSystemTrashBeforeStatus,
      },
    });
  });
});

import { IUrl, newIUrl } from "../../interfaces/IUrl.ts";
import { URLPath } from "./url-path";
import { IsRelativeUrl } from "./url.ts";

import packageJson from "../../../package.json";

/**
 * The tenant in the url: /starsky/t/acme/... (or /t/acme/... without the base path, in
 * development). No tenant segment is the default tenant
 */
const tenantPattern = /^(?:\/starsky)?\/t\/([a-z0-9]+(?:-[a-z0-9]+)*)(?=\/|$)/;

export const TenantFromLocation = (pathname: string = document.location.pathname): string => {
  const match = tenantPattern.exec(pathname);
  return match ? match[1] : "default";
};

/**
 * Base url of a tenant: the default tenant has none (the existing urls)
 * @param tenantId tenant
 */
export const TenantBasePath = (tenantId: string): string => {
  return tenantId === "default" ? "/starsky" : `/starsky/t/${tenantId}`;
};

export class UrlQuery {
  private prefixOverride?: string;

  /**
   * Base of the api urls, including the tenant of the current page
   */
  public get prefix(): string {
    return this.prefixOverride ?? TenantBasePath(TenantFromLocation());
  }

  public set prefix(value: string) {
    this.prefixOverride = value;
  }

  /**
   * Base of the page urls: the same as the api when the page is served under it, otherwise
   * (development server) only the tenant part
   */
  private PagePrefix(): string {
    if (document.location.pathname.includes(this.prefix)) {
      return this.prefix;
    }
    const tenant = TenantFromLocation();
    return tenant === "default" ? "" : `/t/${tenant}`;
  }

  public UrlHomePage(): string {
    return `${this.PagePrefix()}/`;
  }

  public UrlHomeIndexPage(locationHash: string): string {
    if (!IsRelativeUrl(locationHash)) {
      locationHash = "/";
    }
    return `${this.PagePrefix()}${new URLPath().StartOnSlash(locationHash)}`;
  }

  /**
   * Parse the return url based on the query
   * Does NOT add prefix
   * @param locationHash location .search hash
   */
  public GetReturnUrl(locationHash: string): string {
    // ?ReturnUrl=%2F
    const hash = new URLPath().RemovePrefixUrl(locationHash);
    const search = new URLSearchParams(hash);
    const getReturnUrl = search.get("ReturnUrl");

    // add only prefix for default situation
    // an off-site ReturnUrl would make the login page an open redirect
    if (!getReturnUrl || !IsRelativeUrl(getReturnUrl)) {
      // a tenant stays in its tenant after the login
      const tenant = TenantFromLocation();
      const tenantPrefix = tenant === "default" ? "" : this.PagePrefix();
      return `${tenantPrefix}/${new URLPath().AddPrefixUrl("f=/")}`;
    }
    return getReturnUrl;
  }

  /**
   * Is this the return url that the app uses when there is no real target (the logout link
   * passes "/?f=/")? Only a real target (a page the user came from) wins over the tenant
   * the user used last
   * @param returnUrl result of GetReturnUrl
   */
  public IsDefaultReturnUrl(returnUrl: string): boolean {
    return returnUrl === "/?f=/" || returnUrl === this.GetReturnUrl("");
  }

  /**
   * Get the search page
   * @param t query
   */
  public UrlSearchPage(t: string): string {
    return `${this.PagePrefix()}/search?t=${t}`;
  }

  /**
   * Search path based on Location Hash
   */
  public HashSearchPage(historyLocationHash: string): string {
    const url = new URLPath().StringToIUrl(historyLocationHash);
    return `${this.PagePrefix()}/search${new URLPath().IUrlToString(url)}`;
  }

  public UrlTrashPage(): string {
    return `${this.PagePrefix()}/trash?t=!delete!`;
  }

  public UrlImportPage(): string {
    return `${this.PagePrefix()}/import`;
  }

  public UrlPreferencesPage(tab?: string): string {
    if (!tab) {
      return `${this.PagePrefix()}/preferences`;
    }
    return `${this.PagePrefix()}/preferences/?tab=${tab}`;
  }

  public UrlLoginPage(): string {
    return `${this.PagePrefix()}/account/login`;
  }

  public UrlLogoutPage(returnUrl: string): string {
    if (!IsRelativeUrl(returnUrl)) {
      returnUrl = "/?f=/";
    }
    // only escape characters that would break out of this query parameter,
    // the rest of the (validated) relative url stays readable
    const encodedReturnUrl = returnUrl.replace(/[&#%\s+]/g, (c) => encodeURIComponent(c));
    return `${this.PagePrefix()}/account/logout?ReturnUrl=${encodedReturnUrl}`;
  }

  /**
   * The picture of a tenant (members only)
   * @param tenantId tenant
   * @param version changes after an upload, so the browser asks again
   */
  public UrlTenantImage(tenantId: string, version?: number): string {
    const url = `${this.prefix}/api/tenants/${encodeURIComponent(tenantId)}/image`;
    return version ? `${url}?v=${version}` : url;
  }

  /**
   * Replace (put) or remove (delete) the picture of the current tenant
   */
  public UrlTenantImageUpdate(): string {
    return `${this.prefix}/api/tenants/image`;
  }

  /**
   * The tenants of the current user (not behind the tenant membership check)
   */
  public UrlTenantsMine(): string {
    return `${this.prefix}/api/tenants/mine`;
  }

  /**
   * All tenants (list and create: platform administrators)
   */
  public UrlTenants(): string {
    return `${this.prefix}/api/tenants`;
  }

  /**
   * One tenant (delete: platform administrators)
   * @param tenantId tenant
   */
  public UrlTenant(tenantId: string): string {
    return `${this.prefix}/api/tenants/${encodeURIComponent(tenantId)}`;
  }

  /**
   * The folders of one tenant (read and change: platform administrators)
   * @param tenantId tenant
   */
  public UrlTenantFolders(tenantId: string): string {
    return `${this.UrlTenant(tenantId)}/folders`;
  }

  /**
   * Members of the current tenant (tenant administrators)
   */
  public UrlTenantsMembers(): string {
    return `${this.prefix}/api/tenants/members`;
  }

  /**
   * One member of the current tenant (change the role, remove)
   * @param userId id of the user
   */
  public UrlTenantsMember(userId: number): string {
    return `${this.prefix}/api/tenants/members/${userId}`;
  }

  /**
   * Remember the tenant of this page for the next login
   */
  public UrlTenantsLastUsed(): string {
    return `${this.prefix}/api/tenants/last-used`;
  }

  /**
   * Home page of a tenant (a full page load: state of another tenant must not be kept)
   * @param tenantId tenant
   */
  public UrlTenantHomePage(tenantId: string): string {
    // the dev server has no base path
    if (!document.location.pathname.includes("/starsky")) {
      return tenantId === "default" ? "/" : `/t/${tenantId}/`;
    }
    return `${TenantBasePath(tenantId)}/`;
  }

  /**
   * The tenants tab of the preferences of a tenant (a full page load, like the home page)
   * @param tenantId tenant
   */
  public UrlTenantPreferencesPage(tenantId: string): string {
    return `${this.UrlTenantHomePage(tenantId)}preferences?tab=tenants`;
  }

  public UrlLoginApi(): string {
    return `${this.prefix}/api/account/login`;
  }

  public UrlLogoutApi(): string {
    return `${this.prefix}/api/account/logout`;
  }

  public UrlAccountRegisterApi(): string {
    return `${this.prefix}/api/account/register`;
  }

  public UrlAccountRegisterPage(): string {
    return `${this.PagePrefix()}/account/register`;
  }

  public UrlSearchRelativeApi = (f: string, t: string | undefined, pageNumber = 0): string => {
    return (
      `${this.prefix}/api/search/relative-objects?f=` +
      new URLPath().encodeURI(f) +
      "&t=" +
      t +
      "&p=" +
      pageNumber
    );
  };

  public UrlQuerySearchApi = (query: string, pageNumber = 0): string => {
    return `${this.prefix}/api/search?json=true&t=${query}&p=${pageNumber}`;
  };

  public UrlSearchSuggestApi(query: string, system = true): string {
    return `${this.prefix}/api/suggest/?t=${query}&system=${system}`;
  }

  public UrlSearchRemoveCacheApi(): string {
    return `${this.prefix}/api/search/remove-cache`;
  }

  public UrlSearchTrashApi = (pageNumber = 0): string => {
    return `${this.prefix}/api/search/trash?p=${pageNumber}`;
  };

  public UrlAccountStatus = (): string => {
    return `${this.prefix}/api/account/status`;
  };

  public UrlAccountRegisterStatus = (): string => {
    return `${this.prefix}/api/account/register/status`;
  };

  public UrlAccountChangeSecret = (): string => {
    return `${this.prefix}/api/account/change-secret`;
  };

  public UrlCloudImportStatus = (): string => {
    return `${this.prefix}/api/cloud-import/status`;
  };

  public UrlCloudImportSync = (providerId: string): string => {
    return `${this.prefix}/api/cloud-import/sync/${encodeURIComponent(providerId)}`;
  };

  public UrlAccountPermissions = (): string => {
    return `${this.prefix}/api/account/permissions`;
  };

  public KeyAccountPermissionAppSettingsWrite = (): string => {
    return "AppSettingsWrite";
  };

  /**
   * Keep colorClass in URL
   */
  public updateFilePathHash(
    historyLocationHash: string,
    toUpdateFilePath: string,
    clearTSearchQuery?: boolean,
    emptySelectQuery?: boolean
  ): string {
    const url = new URLPath().StringToIUrl(historyLocationHash);
    url.f = toUpdateFilePath;
    // when browsing to a parent folder from a detailview item
    if (clearTSearchQuery) {
      delete url.t;
      delete url.p;
    }
    // when in select mode and navigate next to the select mode is still on but there are no items selected
    if (emptySelectQuery && url.select && url.select?.length >= 1) {
      url.select = [];
    }
    // without the base path (development server) the tenant of the page stays in the url
    return `${this.PagePrefix()}/${new URLPath().IUrlToString(url)}`;
  }

  /**
   * Used with localization hash
   */
  public UrlQueryServerApi = (historyLocationHash: string): string => {
    const requested = new URLPath().StringToIUrl(historyLocationHash);

    const urlObject = newIUrl();
    if (requested.f) {
      urlObject.f = requested.f;
    }
    if (requested.colorClass) {
      urlObject.colorClass = requested.colorClass;
    }
    if (requested.collections === false) {
      urlObject.collections = requested.collections;
    }
    // Not needed in API, but the context is used in detailview (without this the results in issues in the sidemenu)
    if (requested.details) {
      urlObject.details = requested.details;
    }

    if (requested.sort) {
      urlObject.sort = requested.sort;
    }

    return this.UrlIndexServerApi(urlObject);
  };

  /**
   * Get Direct api/index with IUrl
   */
  public UrlIndexServerApi = (urlObject: IUrl): string => {
    return `${this.prefix}/api/index${new URLPath().IUrlToString(urlObject)}`;
  };

  /**
   * Get Direct api/index with IUrl
   */
  public UrlIndexServerApiPath = (path: string): string => {
    return `${this.prefix}/api/index?f=${path}`;
  };

  /**
   * GET: Gets the realtime API
   * @param subPath subpath style
   */
  public UrlQueryInfoApi(subPath: string): string {
    if (!subPath) return "";
    const url = this.urlReplacePath(subPath);
    return `${this.prefix}/api/info?f=${url}&json=true`;
  }

  /**
   * POST to this to update meta information
   */
  public UrlUpdateApi = (): string => {
    return `${this.prefix}/api/update`;
  };

  /**
   * POST to trash this item
   */
  public UrlMoveToTrashApi = (): string => {
    return `${this.prefix}/api/trash/move-to-trash`;
  };

  /**
   * GET recent notifications
   */
  public UrlNotificationsGetApi = (keepAliveServerTime: string): string => {
    return `${this.prefix}/api/notification/notification?dateTime=${keepAliveServerTime}`;
  };

  /**
   * POST to this to search and replace meta information like: tags, descriptions and titles
   */
  public UrlReplaceApi = (): string => {
    return `${this.prefix}/api/replace`;
  };

  /**
   * GET to coordinates
   * @returns url
   */
  public UrlReverseLookup = (latitude: string, longitude: string): string => {
    return `${this.prefix}/api/geo-reverse-lookup?latitude=${latitude}&longitude=${longitude}`;
  };

  /**
   * DELETE to endpoint to remove file from database and disk
   */
  public UrlDeleteApi = (): string => {
    return `${this.prefix}/api/delete`;
  };

  public ImageFormat = (): string => {
    return "webp";
  };

  public UrlThumbnailImageLargeOrExtraLarge = (
    fileHash: string,
    filePath?: string,
    extraLarge = true
  ): string => {
    if (!fileHash) {
      return "";
    }
    if (!extraLarge) {
      return (
        this.prefix +
        "/api/thumbnail/" +
        fileHash +
        `.${this.ImageFormat()}?issingleitem=true&extraLarge=false` +
        "&filePath=" +
        filePath
      );
    }
    return (
      this.prefix +
      "/api/thumbnail/" +
      fileHash +
      `@2000.${this.ImageFormat()}?issingleitem=true&extraLarge=true` +
      "&filePath=" +
      filePath
    );
  };

  public UrlThumbnailImage = (
    fileHash: string,
    filePath: string,
    alwaysLoadImage: boolean
  ): string => {
    if (alwaysLoadImage) {
      return (
        this.prefix + "/api/thumbnail/" + fileHash + `.${this.ImageFormat()}?issingleitem=true`
      );
    }
    return `${this.prefix}/api/thumbnail/small/${fileHash}.${this.ImageFormat()}?f=${filePath}`;
  };

  /**
   * /api/thumbnail/zoom/{f}@{z}
   * @param f filehash
   * @param z zoomfactor
   * @param id filePath
   */
  public UrlThumbnailZoom = (f: string, id: string | undefined, z: number): string => {
    return `${this.prefix}/api/thumbnail/zoom/${f}@${z}?filePath=${id}`;
  };

  public UrlThumbnailJsonApi = (fileHash: string): string => {
    return this.prefix + "/api/thumbnail/" + fileHash + "?json=true";
  };

  public UrlDownloadPhotoApi = (
    f: string,
    isThumbnail: boolean = true,
    cache: boolean = true
  ): string => {
    return (
      this.prefix + "/api/download-photo?f=" + f + "&isThumbnail=" + isThumbnail + "&cache=" + cache
    );
  };

  public UrlApiAppSettings = (): string => {
    return this.prefix + "/api/env/";
  };

  public UrlApiFeaturesAppSettings = (): string => {
    return `${this.prefix}/api/env/features?v=` + packageJson.version;
  };

  public UrlApiDesktopEditorOpenAmountConfirmationChecker = (): string => {
    return `${this.prefix}/api/desktop-editor/amount-confirmation`;
  };

  public UrlApiDesktopEditorOpen = (): string => {
    return `${this.prefix}/api/desktop-editor/open`;
  };

  /**
   * url create a zip
   */
  public UrlExportPostZipApi = (): string => {
    return this.prefix + "/api/export/create-zip/";
  };

  /**
   * export/zip/SR497519527.zip?json=true
   */
  public UrlExportZipApi = (createZipId: string, json: boolean = true): string => {
    return this.prefix + "/api/export/zip/" + createZipId + ".zip?json=" + json;
  };

  /**
   * Url of Sync (no need to encode parentFolder before input)
   * @param parentFolder no need to encode this (done in this method)
   */
  public UrlSync(parentFolder: string): string {
    return this.prefix + "/api/synchronize?f=" + new URLPath().encodeURI(parentFolder);
  }

  /**
   * Rename the file on disk and in the database
   */
  public UrlDiskRename(): string {
    return this.prefix + "/api/disk/rename";
  }

  /**
   * Create an directory on disk and database
   */
  public UrlDiskMkdir(): string {
    return this.prefix + "/api/disk/mkdir";
  }

  public UrlImportApi(): string {
    return this.prefix + "/api/import";
  }

  public UrlUploadApi(): string {
    return this.prefix + "/api/upload";
  }

  public UrlAllowedTypesThumb(filename: string): string {
    return this.prefix + "/api/allowed-types/thumb?f=" + filename;
  }

  public UrlHealthDetails(): string {
    return `${this.prefix}/api/health/details`;
  }

  public UrlHealthReleaseInfo(v: string): string {
    if (!v) return `${this.prefix}/api/health/release-info`;
    return `${this.prefix}/api/health/release-info?v=${encodeURIComponent(v)}`;
  }

  public UrlHealthCheckForUpdates(): string {
    return `${this.prefix}/api/health/check-for-updates`;
  }

  public UrlRemoveCache(parentFolder: string): string {
    return this.prefix + "/api/remove-cache?json=true&f=" + parentFolder;
  }

  public UrlGeoSync(): string {
    return this.prefix + "/api/geo/sync";
  }

  public UrlGeoStatus(arg0: string): string {
    return this.prefix + "/api/geo/status/?f=" + arg0;
  }

  public UrlThumbnailGeneration(): string {
    return this.prefix + "/api/thumbnail-generation";
  }

  public UrlPublish(): string {
    return this.prefix + "/api/publish";
  }

  public UrlPublishCreate(): string {
    return this.prefix + "/api/publish/create";
  }

  public UrlPublishExist(itemName: string | null): string {
    return this.prefix + `/api/publish/exist?itemName=${itemName}`;
  }

  public UrlPublishRemoteCreate(): string {
    return this.prefix + "/api/publish-remote/create";
  }

  public UrlPublishRemoteStatus(publishProfileName: string): string {
    return this.prefix + `/api/publish-remote/status?publishProfileName=${publishProfileName}`;
  }

  public UrlRealtime(): string {
    let url = globalThis.location.protocol === "https:" ? "wss:" : "ws:";
    url += "//" + globalThis.location.host + this.prefix + "/realtime";
    return url;
  }

  /**
   * Batch rename photos preview
   */
  public UrlBatchRenamePreview(): string {
    return this.prefix + "/api/batch-rename/preview";
  }

  /**
   * Batch rename photos execute
   */
  public UrlBatchRenameExecute(): string {
    return this.prefix + "/api/batch-rename/execute";
  }

  public DocsGettingStartedFirstSteps(): string {
    return "https://docs.qdraw.nl/docs/getting-started/first-steps";
  }

  /**
   * Preview timezone shift
   */
  public UrlTimezonePreview(): string {
    return this.prefix + "/api/meta-time-correct/timezone-preview";
  }

  /**
   * Execute timezone shift
   */
  public UrlTimezoneExecute(): string {
    return this.prefix + "/api/meta-time-correct/timezone-execute";
  }

  /**
   * Preview offset shift
   */
  public UrlOffsetPreview(): string {
    return this.prefix + "/api/meta-time-correct/offset-preview";
  }

  /**
   * Execute offset shift
   */
  public UrlOffsetExecute(): string {
    return this.prefix + "/api/meta-time-correct/offset-execute";
  }

  /**
   * Preview batch rename for offset shift
   */
  public UrlBatchRenameOffsetPreview(): string {
    return this.prefix + "/api/batch-rename-datetime/offset-preview";
  }

  /**
   * Execute batch rename for offset shift
   */
  public UrlBatchRenameOffsetExecute(): string {
    return this.prefix + "/api/batch-rename-datetime/offset-execute";
  }

  /**
   * Preview batch rename for timezone shift
   */
  public UrlBatchRenameTimezonePreview(): string {
    return this.prefix + "/api/batch-rename-datetime/timezone-preview";
  }

  /**
   * Execute batch rename for timezone shift
   */
  public UrlBatchRenameTimezoneExecute(): string {
    return this.prefix + "/api/batch-rename-datetime/timezone-execute";
  }

  public UrlGeoLocationNameCityTimezone(dateTime: string, city: string): string {
    return `${this.prefix}/api/geo-location-name/city-timezone?dateTime=${encodeURIComponent(dateTime)}&city=${encodeURIComponent(city)}`;
  }

  public UrlGeoLocationNameCity(city: string): string {
    return `${this.prefix}/api/geo-location-name/city?city=${encodeURIComponent(city)}`;
  }

  private urlReplacePath(input: string): string {
    const output = input.replaceAll("#", "");
    return output.replaceAll("+", "%2B");
  }

  public UrlGeoReverseNominatim(latitude: number, longitude: number): string {
    return `${this.prefix}/api/geo-reverse-nominatim?format=json&lat=${latitude}&lon=${longitude}&addressdetails=1`;
  }
}

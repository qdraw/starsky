import React, { useRef, useState } from "react";
import useGlobalSettings from "../../../hooks/use-global-settings";
import { ResetTenants } from "../../../hooks/use-tenants/use-tenants";
import { ITenantListItem } from "../../../interfaces/ITenants";
import localization from "../../../localization/localization.json";
import FetchPost from "../../../shared/fetch/fetch-post";
import { Language } from "../../../shared/language";
import { ScaleImageToBlob } from "../../../shared/scale-image-to-blob";
import { UrlQuery } from "../../../shared/url/url-query";
import TenantAvatar from "../../atoms/tenant-avatar/tenant-avatar";

interface IPreferencesTenantsImageProps {
  tenant: ITenantListItem;
}

/**
 * Picture of the current tenant, shown in the tenant switcher. Only rendered for
 * administrators of a tenant that is not the default (the default has no tenant row)
 */
const PreferencesTenantsImage: React.FunctionComponent<IPreferencesTenantsImageProps> = ({
  tenant
}) => {
  const settings = useGlobalSettings();
  const language = new Language(settings.language);
  const MessageTenantImage = language.key(localization.MessageTenantImage);
  const MessageTenantImageChoose = language.key(localization.MessageTenantImageChoose);
  const MessageTenantImageRemove = language.key(localization.MessageTenantImageRemove);
  const MessageTenantImageError = language.key(localization.MessageTenantImageError);

  const fileInput = useRef<HTMLInputElement>(null);
  const [error, setError] = useState<string | null>(null);
  const [loading, setLoading] = useState(false);
  // the picture of the list is loaded again after a change
  const [version, setVersion] = useState<number | undefined>(undefined);
  const [hasImage, setHasImage] = useState(tenant.hasImage === true);

  const done = (statusCode: number, nextHasImage: boolean) => {
    setLoading(false);
    if (statusCode !== 200) {
      setError(MessageTenantImageError);
      return;
    }
    setError(null);
    setHasImage(nextHasImage);
    setVersion(Date.now());
    // the switcher reads the same list
    ResetTenants();
  };

  const upload = async (file: File) => {
    setLoading(true);
    const blob = await ScaleImageToBlob(file);
    if (!blob) {
      setLoading(false);
      setError(MessageTenantImageError);
      return;
    }
    const response = await FetchPost(new UrlQuery().UrlTenantImageUpdate(), blob, "put", {
      "Content-Type": blob.type
    });
    done(response.statusCode, true);
  };

  const remove = async () => {
    setLoading(true);
    const response = await FetchPost(new UrlQuery().UrlTenantImageUpdate(), "", "delete");
    done(response.statusCode, false);
  };

  return (
    <>
      <div className="content--subheader">{MessageTenantImage}</div>
      <div className="content--text" data-test="preferences-tenant-image">
        <TenantAvatar
          className="tenant-switcher__avatar"
          tenant={{ ...tenant, hasImage }}
          version={version}
        />{" "}
        <input
          ref={fileInput}
          type="file"
          accept="image/png,image/jpeg,image/webp"
          hidden
          data-test="preferences-tenant-image-file"
          onChange={(e) => {
            const file = e.target.files?.[0];
            e.target.value = "";
            if (file) void upload(file);
          }}
        />
        <button
          className="btn btn--default"
          type="button"
          data-test="preferences-tenant-image-choose"
          disabled={loading}
          onClick={() => fileInput.current?.click()}
        >
          {MessageTenantImageChoose}
        </button>
        {hasImage ? (
          <button
            className="btn btn--default"
            type="button"
            data-test="preferences-tenant-image-remove"
            disabled={loading}
            onClick={() => void remove()}
          >
            {MessageTenantImageRemove}
          </button>
        ) : null}
        {error && (
          <div data-test="preferences-tenant-image-warning" className="warning-box">
            {error}
          </div>
        )}
      </div>
    </>
  );
};

export default PreferencesTenantsImage;

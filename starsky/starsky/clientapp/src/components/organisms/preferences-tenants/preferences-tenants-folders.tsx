import React, { useEffect, useState } from "react";
import useGlobalSettings from "../../../hooks/use-global-settings";
import { ITenantFolders } from "../../../interfaces/ITenants";
import localization from "../../../localization/localization.json";
import FetchGet from "../../../shared/fetch/fetch-get";
import FetchPost from "../../../shared/fetch/fetch-post";
import { Language } from "../../../shared/language";
import { UrlQuery } from "../../../shared/url/url-query";
import ButtonStyled from "../../atoms/button-styled/button-styled";

interface IPreferencesTenantsFoldersProps {
  tenantId: string;
}

/**
 * Change the folders of one tenant (platform administrators). The fields start with the folders
 * in use; an empty field goes back to the default place in the tenants folder
 */
const PreferencesTenantsFolders: React.FunctionComponent<IPreferencesTenantsFoldersProps> = ({
  tenantId
}) => {
  const settings = useGlobalSettings();
  const language = new Language(settings.language);
  const MessageTenantFolders = language.key(localization.MessageTenantFolders);
  const MessageStorage = language.key(localization.MessageTenantFoldersStorage);
  const MessageThumbnails = language.key(localization.MessageTenantFoldersThumbnails);
  const MessageTemp = language.key(localization.MessageTenantFoldersTemp);
  const MessageSave = language.key(localization.MessageTenantFoldersSave);
  const MessageHint = language.key(localization.MessageTenantFoldersHint);
  const MessageSaved = language.key(localization.MessageTenantFoldersSaved);
  const MessageInvalid = language.key(localization.MessageTenantFoldersInvalid);
  const MessageConfirm = language.key(localization.MessageTenantFoldersConfirm);
  const MessageError = language.key(localization.MessageTenantMemberError);

  const [storage, setStorage] = useState("");
  const [thumbnails, setThumbnails] = useState("");
  const [temp, setTemp] = useState("");
  const [loaded, setLoaded] = useState(false);
  const [message, setMessage] = useState<{ text: string; ok: boolean } | null>(null);
  const [loading, setLoading] = useState(false);

  useEffect(() => {
    let active = true;
    void (async () => {
      const response = await FetchGet(new UrlQuery().UrlTenantFolders(tenantId));
      if (!active) return;
      if (response.statusCode === 200 && response.data) {
        const folders = response.data as ITenantFolders;
        setStorage(folders.storageFolder);
        setThumbnails(folders.thumbnailTempFolder);
        setTemp(folders.tempFolder);
        setLoaded(true);
      } else {
        setMessage({ text: MessageError, ok: false });
      }
    })();
    return () => {
      active = false;
    };
  }, [tenantId, MessageError]);

  const save = async () => {
    if (!globalThis.confirm(MessageConfirm)) return;
    setLoading(true);
    const response = await FetchPost(
      new UrlQuery().UrlTenantFolders(tenantId),
      JSON.stringify({
        storageFolder: storage.trim(),
        thumbnailTempFolder: thumbnails.trim(),
        tempFolder: temp.trim()
      }),
      "put",
      { "Content-Type": "application/json" }
    );
    setLoading(false);
    if (response.statusCode === 200) {
      setMessage({ text: MessageSaved, ok: true });
    } else if (response.statusCode === 400) {
      setMessage({ text: MessageInvalid, ok: false });
    } else {
      setMessage({ text: MessageError, ok: false });
    }
  };

  const field = (id: string, label: string, value: string, set: (v: string) => void) => (
    <>
      <label htmlFor={`tenant-folder-${tenantId}-${id}`}>{label}</label>
      <input
        className="form-control"
        id={`tenant-folder-${tenantId}-${id}`}
        spellCheck={false}
        maxLength={1024}
        data-test={`preferences-tenant-folder-${id}`}
        disabled={!loaded || loading}
        value={value}
        onChange={(e) => set(e.target.value)}
      />
    </>
  );

  return (
    <form
      className="form-inline"
      data-test={`preferences-tenant-folders-${tenantId}`}
      onSubmit={(e) => {
        e.preventDefault();
        if (loaded) void save();
      }}
    >
      <div className="content--subheader">
        {MessageTenantFolders} ({tenantId})
      </div>
      <div className="content--text">
        {field("storage", MessageStorage, storage, setStorage)}
        {field("thumbnails", MessageThumbnails, thumbnails, setThumbnails)}
        {field("temp", MessageTemp, temp, setTemp)}
        <div>{MessageHint}</div>
        {message && (
          <div
            data-test="preferences-tenant-folders-message"
            className={message.ok ? "" : "warning-box"}
          >
            {message.text}
          </div>
        )}
        <ButtonStyled
          className="btn btn--default"
          type="submit"
          data-test="preferences-tenant-folders-save"
          disabled={!loaded || loading}
        >
          {MessageSave}
        </ButtonStyled>
      </div>
    </form>
  );
};

export default PreferencesTenantsFolders;

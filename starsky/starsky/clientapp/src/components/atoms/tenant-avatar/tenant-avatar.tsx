import React from "react";
import { ITenantListItem } from "../../../interfaces/ITenants";
import { UrlQuery } from "../../../shared/url/url-query";

interface ITenantAvatarProps {
  tenant: ITenantListItem;
  className?: string;
  /** changes after an upload, so the browser asks for the picture again */
  version?: number;
}

/**
 * The picture of a tenant, or its first letter when it has none
 */
const TenantAvatar: React.FunctionComponent<ITenantAvatarProps> = ({
  tenant,
  className,
  version
}) => {
  return (
    <span className={className} data-test={`tenant-avatar-${tenant.tenantId}`}>
      {tenant.hasImage ? (
        <img
          className="tenant-avatar__image"
          src={new UrlQuery().UrlTenantImage(tenant.tenantId, version)}
          alt=""
        />
      ) : (
        tenant.displayName.charAt(0).toUpperCase()
      )}
    </span>
  );
};

export default TenantAvatar;

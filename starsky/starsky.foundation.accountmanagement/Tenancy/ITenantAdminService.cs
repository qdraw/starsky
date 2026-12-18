using System.Collections.Generic;
using System.Threading.Tasks;
using starsky.foundation.database.Models;
using starsky.foundation.platform.Tenancy;

namespace starsky.foundation.accountmanagement.Tenancy;

public enum TenantAdminResult
{
	Ok,
	InvalidId,
	AlreadyExists,
	NotFound,

	/// <summary>
	///     The default tenant always exists with the existing folders
	/// </summary>
	DefaultTenant,

	/// <summary>
	///     Folders are relative, or overlap with the folders of another tenant
	/// </summary>
	InvalidFolders,

	/// <summary>
	///     The folders could not be created, or the creator could not become administrator;
	///     the tenant is not created
	/// </summary>
	ProvisioningFailed,
	InvalidState,

	/// <summary>
	///     Not a png, jpeg or webp picture, empty, or too large (MaxImageBytes)
	/// </summary>
	InvalidImage
}

public sealed record TenantImage(byte[] Content, string ContentType);

/// <summary>
///     The folders a tenant uses now (absolute). IsExplicit: at least one was chosen by an
///     administrator, otherwise all three are in the TenantsRoot layout
/// </summary>
public sealed record TenantFolders(
	string StorageFolder,
	string ThumbnailTempFolder,
	string TempFolder,
	bool IsExplicit);

public sealed class TenantOverviewItem
{
	public required string TenantId { get; init; }
	public required string DisplayName { get; init; }
	public required TenantState State { get; init; }
}

/// <summary>
///     Tenant lifecycle. The caller must be a platform administrator
/// </summary>
public interface ITenantAdminService
{
	Task<List<TenantOverviewItem>> ListAsync();

	/// <summary>
	///     Provisioning -> folders -> Active. The creator becomes Administrator of the new tenant
	/// </summary>
	Task<TenantAdminResult> CreateAsync(string tenantId, string displayName, int creatorUserId,
		TenantRoots? roots = null);

	/// <summary>
	///     No user access, nothing is removed. Active and Disabled only
	/// </summary>
	Task<TenantAdminResult> SetEnabledAsync(string tenantId, bool enabled);

	/// <summary>
	///     Marks the tenant Deleting. Does not remove files or rows: that is a separate cleanup
	/// </summary>
	Task<TenantAdminResult> DeleteAsync(string tenantId);

	/// <summary>
	///     IRREVERSIBLE: removes the data of a tenant that is Deleting: its rows in the database,
	///     its memberships and, when they are in the TenantsRoot layout, its folders (explicit
	///     folders chosen by an administrator are left alone). The tenant becomes Deleted and
	///     its id is never free again
	/// </summary>
	Task<TenantAdminResult> PurgeAsync(string tenantId);

	/// <summary>
	///     The picture of a tenant, null when it has none (the default tenant never has one)
	/// </summary>
	Task<TenantImage?> GetImageAsync(string tenantId);

	/// <summary>
	///     Replace the picture. The content is checked, not the content type of the request
	/// </summary>
	Task<TenantAdminResult> SetImageAsync(string tenantId, byte[] image);

	Task<TenantAdminResult> RemoveImageAsync(string tenantId);

	/// <summary>
	///     The folders of a tenant, null for the default tenant (it uses the application settings)
	///     or an unknown tenant
	/// </summary>
	Task<TenantFolders?> GetFoldersAsync(string tenantId);

	/// <summary>
	///     Point an Active or Disabled tenant to other folders (null: the TenantsRoot layout).
	///     Validated like at creation and created when missing. Files are NOT moved: the index
	///     keeps its paths, so the files must be in the new storage folder (then run a sync)
	/// </summary>
	Task<TenantAdminResult> SetFoldersAsync(string tenantId, TenantRoots roots);
}

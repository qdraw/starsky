using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Caching.Memory;
using starsky.foundation.accountmanagement.Helpers;
using starsky.foundation.accountmanagement.Interfaces;
using starsky.foundation.accountmanagement.Models;
using starsky.foundation.accountmanagement.Models.Account;
using starsky.foundation.database.Data;
using starsky.foundation.database.Models.Account;
using starsky.foundation.injection;
using starsky.foundation.platform.Interfaces;
using starsky.foundation.platform.Models;
using starsky.foundation.platform.Tenancy;
using starsky.foundation.realtime.Interfaces;
using AuthenticationProperties = Microsoft.AspNetCore.Authentication.AuthenticationProperties;

[assembly: InternalsVisibleTo("starskytest")]

namespace starsky.foundation.accountmanagement.Services;

[Service(typeof(IUserManager), InjectionLifetime = InjectionLifetime.Scoped)]
public sealed class UserManager : IUserManager
{
	public enum AppPermissions
	{
		AppSettingsWrite = 10
	}


	private const string AllUsersCacheKey = "UserManager_AllUsers";

	private static readonly List<AppPermissions> AllPermissions = new()
	{
		AppPermissions.AppSettingsWrite
	};

	private readonly AppSettings _appSettings;
	private readonly IMemoryCache? _cache;
	private readonly ApplicationDbContext _dbContext;
	private readonly IWebLogger _logger;

	private readonly ITenantContext? _tenantContext;
	private readonly IWebSocketConnectionsService? _sockets;

	public UserManager(ApplicationDbContext dbContext, AppSettings appSettings, IWebLogger logger,
		IMemoryCache? memoryCache = null, ITenantContext? tenantContext = null,
		IWebSocketConnectionsService? sockets = null)
	{
		_sockets = sockets;
		_tenantContext = tenantContext;
		_dbContext = dbContext;
		_cache = memoryCache;
		_appSettings = appSettings;
		_logger = logger;
	}

	/// <summary>
	///     Roles are per tenant: the role of a user is the role in the tenant of this request
	/// </summary>
	private string TenantId => _tenantContext?.TenantId ?? TenantIdHelper.DefaultTenantId;

	/// <summary>
	///     Return the number of users in the database
	/// </summary>
	/// <returns></returns>
	public async Task<UserOverviewModel> AllUsersAsync()
	{
		if ( IsCacheEnabled() &&
			 _cache?.TryGetValue(AllUsersCacheKey, out var objectAllUsersResult) == true )
		{
			return new UserOverviewModel(( List<User>? ) objectAllUsersResult);
		}

		try
		{
			var allUsers = await _dbContext.Users.TagWith("AllUsersAsync").ToListAsync();
			if ( IsCacheEnabled() )
			{
				_cache!.Set(AllUsersCacheKey, allUsers,
					new TimeSpan(99, 0, 0));
			}

			return new UserOverviewModel(allUsers);
		}
		catch ( RetryLimitExceededException exception )
		{
			_logger.LogError(exception,
				"[User Manager] RetryLimitExceededException [catch-ed]");
		}

		return new UserOverviewModel();
	}

	/// <summary>
	///     Check if the user exist by username
	/// </summary>
	/// <param name="identifier">email</param>
	/// <returns>null or user</returns>
	public User? Exist(string identifier)
	{
		var credential = _dbContext.Credentials.FirstOrDefault(p => p.Identifier == identifier);
		if ( credential == null )
		{
			return null;
		}

		var user = _dbContext.Users.FirstOrDefault(p => p.Id == credential.UserId);
		return user;
	}

	public async Task<User?> ExistAsync(int userTableId)
	{
		if ( !IsCacheEnabled() )
		{
			return await _dbContext.Users.FirstOrDefaultAsync(p => p.Id == userTableId);
		}

		var users = ( await AllUsersAsync() ).Users;
		return users.Find(p => p.Id == userTableId);
	}

	/// <summary>
	///     Add a new user, including Roles and UserRoles
	/// </summary>
	/// <param name="name">Nice Name, default string.Empty</param>
	/// <param name="credentialTypeCode">default is: Email</param>
	/// <param name="identifier">an email address, e.g. dont@mail.us</param>
	/// <param name="secret">Password</param>
	/// <returns>result object</returns>
	public async Task<SignUpResult> SignUpAsync(string name,
		string credentialTypeCode, string? identifier, string? secret,
		bool joinCurrentTenant = true)
	{
		var credentialType = await AddDefaultCredentialType(credentialTypeCode);
		var roles = AddDefaultRoles();
		AddDefaultPermissions();
		AddDefaultRolePermissions();

		if ( string.IsNullOrEmpty(identifier) || string.IsNullOrEmpty(secret) )
		{
			return new SignUpResult(success: false, error: SignUpResultError.NullString);
		}

		// The email is stored in the Credentials database
		var user = Exist(identifier);
		var isNewUser = user == null;
		if ( user == null )
		{
			// Check if user not already exist
			var createdDate = DateTime.UtcNow;
			// the first user of the installation owns the platform (may create tenants)
			user = new User
			{
				Name = name,
				Created = createdDate,
				IsPlatformAdmin = !await _dbContext.Users.AnyAsync()
			};

			await _dbContext.Users.AddAsync(user);
			await _dbContext.SaveChangesAsync();
			await AddUserToCache(user);

			// to get the id
			user = await _dbContext.Users.FirstOrDefaultAsync(p => p.Created == createdDate);

			if ( user == null )
			{
				throw new AggregateException("user should not be null");
			}
		}

		// Only a NEW user gets a role, in this tenant. An existing user (also one without any
		// membership) never does: otherwise registering with an e-mail address that exists, on the
		// url of another tenant, would join that tenant (or undo that an administrator removed the
		// user). Joining a tenant is done by a tenant administrator
		if ( isNewUser && joinCurrentTenant )
		{
			var roleToAdd = roles.Find(p => p.Code == GetRoleAddToUser(identifier, user));
			AddToRole(user, roleToAdd);
		}

		if ( credentialType == null )
		{
			return new SignUpResult(success: false,
				error: SignUpResultError.CredentialTypeNotFound);
		}

		var credential =
			await _dbContext.Credentials.FirstOrDefaultAsync(p => p.Identifier == identifier);
		if ( credential != null )
		{
			return new SignUpResult(user, true);
		}

		// Check if credential not already exist
		credential = new Credential
		{
			UserId = user.Id,
			CredentialTypeId = credentialType.Id,
			Identifier = identifier,
			IterationCount = IterationCountType.Iterate100KSha256
		};
		var salt = Pbkdf2Hasher.GenerateRandomSalt();
		var hash = Pbkdf2Hasher.ComputeHash(secret, salt);

		credential.Secret = hash;
		credential.Extra = Convert.ToBase64String(salt);
		await _dbContext.Credentials.AddAsync(credential);
		await _dbContext.SaveChangesAsync();

		return new SignUpResult(user, true);
	}

	/// <summary>
	///     Add a link between the user and the role (for example Admin)
	/// </summary>
	/// <param name="user">AccountUser object</param>
	/// <param name="roleCode">RoleCode</param>
	public void AddToRole(User user, string roleCode)
	{
		var role = _dbContext.Roles.TagWith("AddToRole").FirstOrDefault(r => r.Code == roleCode);

		if ( role == null )
		{
			return;
		}

		AddToRole(user, role);
	}

	/// <summary>
	///     Add a link between the user and the role (for example Admin)
	/// </summary>
	/// <param name="user">AccountUser object</param>
	/// <param name="role">Role object</param>
	public void AddToRole(User user, Role? role)
	{
		var userRole =
			_dbContext.UserRoles.FirstOrDefault(p =>
				p.User != null && p.User.Id == user.Id && p.TenantId == TenantId);

		if ( userRole != null || role == null )
		{
			return;
		}

		// Add a user role based on a user id
		userRole = new UserRole { UserId = user.Id, RoleId = role.Id, TenantId = TenantId };
		_dbContext.UserRoles.Add(userRole);
		_dbContext.SaveChanges();
	}

	public async Task<bool> SetPlatformAdminAsync(int userId, bool isPlatformAdmin)
	{
		var user = await _dbContext.Users.FindAsync(userId);
		if ( user == null )
		{
			return false;
		}

		user.IsPlatformAdmin = isPlatformAdmin;
		await _dbContext.SaveChangesAsync();
		await AddUserToCache(user);
		return true;
	}

	public void RemoveFromRole(User user, string roleCode)
	{
		var role = _dbContext.Roles.TagWith("RemoveFromRole").FirstOrDefault(r =>
			string.Equals(r.Code, roleCode, StringComparison.OrdinalIgnoreCase));

		if ( role == null )
		{
			return;
		}

		RemoveFromRole(user, role);
	}

	public void RemoveFromRole(User user, Role role)
	{
		var userRole = _dbContext.UserRoles.Find(user.Id, TenantId, role.Id);

		if ( userRole == null )
		{
			return;
		}

		_dbContext.UserRoles.Remove(userRole);
		_dbContext.SaveChanges();
	}

	public ChangeSecretResult ChangeSecret(string credentialTypeCode, string? identifier,
		string secret)
	{
		var credentialType = _dbContext.CredentialTypes.FirstOrDefault(ct =>
			ct.Code != null && ct.Code.ToLower().Equals(credentialTypeCode.ToLower()));

		if ( credentialType == null )
		{
			return new ChangeSecretResult(false, ChangeSecretResultError.CredentialTypeNotFound);
		}

		var credential = _dbContext.Credentials.TagWith("ChangeSecret").FirstOrDefault(c =>
			c.CredentialTypeId == credentialType.Id && c.Identifier == identifier);

		if ( credential == null || identifier == null )
		{
			return new ChangeSecretResult(false, ChangeSecretResultError.CredentialNotFound);
		}

		var salt = Pbkdf2Hasher.GenerateRandomSalt();
		var hash = Pbkdf2Hasher.ComputeHash(secret, salt);

		credential.IterationCount = IterationCountType.Iterate100KSha256;
		credential.Secret = hash;
		credential.Extra = Convert.ToBase64String(salt);
		_dbContext.Credentials.Update(credential);
		_dbContext.SaveChanges();

		if ( IsCacheEnabled() )
		{
			_cache!.Set(CredentialCacheKey(credentialType, identifier),
				credential, new TimeSpan(99, 0, 0));
		}

		return new ChangeSecretResult(true);
	}


	/// <summary>
	///     Get the CredentialType by the credentialTypeCode
	/// </summary>
	/// <param name="credentialTypeCode">code to get the CredentialType</param>
	/// <returns>CredentialType</returns>
	public CredentialType? GetCachedCredentialType(string credentialTypeCode)
	{
		var cacheKey = "credentialTypeCode_" + credentialTypeCode;
		// Add caching for credentialType
		if ( IsCacheEnabled() && _cache?.TryGetValue(cacheKey,
				out var objectCredentialTypeCode) == true )
		{
			return ( CredentialType? ) objectCredentialTypeCode;
		}

		var credentialTypeSelect = _dbContext.CredentialTypes.AsNoTracking()
			.TagWith("CredentialType").Where(ct =>
				ct.Code != null && ct.Code.ToLower().Equals(credentialTypeCode.ToLower()))
			.Select(x => new { x.Id, x.Code, x.Name, x.Position }).FirstOrDefault();

		if ( credentialTypeSelect == null )
		{
			return null;
		}

		var credentialType = new CredentialType
		{
			Id = credentialTypeSelect.Id,
			Code = credentialTypeSelect.Code,
			Name = credentialTypeSelect.Name,
			Position = credentialTypeSelect.Position
		};

		if ( IsCacheEnabled() )
		{
			_cache!.Set(cacheKey, credentialType,
				new TimeSpan(99, 0, 0));
		}

		return credentialType;
	}

	public bool PreflightValidate(string userName, string password, string confirmPassword)
	{
		var model = new RegisterViewModel
		{
			Email = userName,
			Password = password,
			ConfirmPassword = confirmPassword
		};

		var context = new ValidationContext(model, null, null);
		var results = new List<ValidationResult>();
		return Validator.TryValidateObject(
			model, context, results,
			true
		);
	}

	/// <summary>
	///     Is the username and password combination correct
	/// </summary>
	/// <param name="credentialTypeCode">default: email</param>
	/// <param name="identifier">email</param>
	/// <param name="secret">password</param>
	/// <returns>status</returns>
	public async Task<ValidateResult> ValidateAsync(string credentialTypeCode,
		string? identifier, string secret)
	{
		// No Password
		if ( string.IsNullOrWhiteSpace(secret) )
		{
			return new ValidateResult(success: false, error: ValidateResultError.SecretNotValid);
		}

		var credentialType = GetCachedCredentialType(credentialTypeCode);

		if ( credentialType == null )
		{
			return new ValidateResult(success: false,
				error: ValidateResultError.CredentialTypeNotFound);
		}

		var credential = CachedCredential(credentialType, identifier);

		if ( credential?.Extra == null )
		{
			// Do the same hashing work as for a known account, so the response time does not
			// tell whether the identifier exists
			Pbkdf2Hasher.ComputeHash(secret, UnknownIdentifierSalt);
			return new ValidateResult(success: false,
				error: ValidateResultError.CredentialNotFound);
		}

		var userData = ( await AllUsersAsync() ).Users.Find(p => p.Id == credential.UserId);
		if ( userData == null )
		{
			return new ValidateResult(success: false, error: ValidateResultError.UserNotFound);
		}

		if ( userData.LockoutEnabled && userData.LockoutEnd >= DateTime.UtcNow )
		{
			return new ValidateResult(success: false, error: ValidateResultError.Lockout);
		}

		// To compare the secret
		var salt = Convert.FromBase64String(credential.Extra);
		var iterationSecure = credential.IterationCount == IterationCountType.Iterate100KSha256;

		var hashedPassword =
			Pbkdf2Hasher.ComputeHash(secret, salt, iterationSecure, iterationSecure);

		if ( IsSecretEqual(credential.Secret, hashedPassword) )
		{
			// to be removed in future releases
			await TransformToNewIterationAsync(credential, salt, secret, credentialType);

			return await ResetAndSuccess(userData.AccessFailedCount, credential.UserId, userData);
		}

		return await SetLockIfFailedCountIsToHigh(credential.UserId);
	}

	private static readonly byte[] UnknownIdentifierSalt = new byte[16];

	/// <summary>
	///     Compare hashes without an early exit on the first different character
	/// </summary>
	internal static bool IsSecretEqual(string? storedHash, string computedHash)
	{
		return storedHash != null && CryptographicOperations.FixedTimeEquals(
			Encoding.UTF8.GetBytes(storedHash), Encoding.UTF8.GetBytes(computedHash));
	}

	public async Task<bool> SignIn(HttpContext httpContext, User? user, bool isPersistent = false)
	{
		if ( user == null )
		{
			return false;
		}

		var claims = GetUserClaims(user).ToList();
		if ( claims.Count == 0 )
		{
			return false;
		}

		var identity =
			new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
		var principal = new ClaimsPrincipal(identity);

		await httpContext.SignInAsync(
			CookieAuthenticationDefaults.AuthenticationScheme,
			principal,
			new AuthenticationProperties { IsPersistent = isPersistent }
		);

		// Required in the direct context;  when using a REST like call
		httpContext.User = principal;
		return true;
	}

	/// <summary>
	///     Remove user from database
	/// </summary>
	/// <param name="credentialTypeCode">default: email</param>
	/// <param name="identifier">email address</param>
	/// <returns>status</returns>
	public async Task<ValidateResult> RemoveUser(string credentialTypeCode,
		string identifier)
	{
		var credentialType = GetCachedCredentialType(credentialTypeCode);
		if ( credentialType == null )
		{
			return new ValidateResult
			{
				Success = false,
				Error = ValidateResultError.CredentialTypeNotFound
			};
		}

		var credential = await _dbContext.Credentials.FirstOrDefaultAsync(c =>
			c.CredentialTypeId == credentialType.Id && c.Identifier == identifier);

		if ( credential == null )
		{
			return new ValidateResult
			{
				Success = false,
				Error = ValidateResultError.CredentialNotFound
			};
		}

		var user = await _dbContext.Users.FirstOrDefaultAsync(p => p.Id == credential.UserId);

		// the user is global: all memberships go with it
		var userRoles = await _dbContext.UserRoles
			.Where(p => p.UserId == credential.UserId).ToListAsync();

		// a user without membership (registered on a tenant url, or removed everywhere) is removable
		if ( user == null )
		{
			return new ValidateResult
			{
				Success = false,
				Error = ValidateResultError.CredentialNotFound
			};
		}

		_dbContext.Credentials.Remove(credential);
		_dbContext.Users.Remove(user);
		_dbContext.UserRoles.RemoveRange(userRoles);
		await _dbContext.SaveChangesAsync();

		await RemoveUserFromCacheAsync(user);

		// an open socket is authorised at connect only: the deleted user may not keep listening
		if ( _sockets != null )
		{
			await _sockets.CloseConnectionsAsync(null, user.Id, "User removed");
		}

		return new ValidateResult { Success = true };
	}

	public async Task SignOut(HttpContext httpContext)
	{
		await httpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
	}

	public int GetCurrentUserId(HttpContext httpContext)
	{
		if ( httpContext.User.Identity?.IsAuthenticated == false )
		{
			return -1;
		}

		var claim =
			httpContext.User.Claims.FirstOrDefault(c => c.Type == ClaimTypes.NameIdentifier);

		if ( claim == null )
		{
			return -1;
		}

		if ( !int.TryParse(claim.Value, out var currentUserId) )
		{
			return -1;
		}

		return currentUserId;
	}

	public User? GetCurrentUser(HttpContext httpContext)
	{
		var currentUserId = GetCurrentUserId(httpContext);

		return currentUserId == -1 ? null : _dbContext.Users.Find(currentUserId);
	}

	public User? GetUser(string credentialTypeCode, string identifier)
	{
		var credentialType = GetCachedCredentialType(credentialTypeCode);
		if ( credentialType == null )
		{
			return null;
		}

		var credential = _dbContext.Credentials.FirstOrDefault(c =>
			c.CredentialTypeId == credentialType.Id && c.Identifier == identifier);
		if ( credential == null )
		{
			return null;
		}

		return _dbContext.Users.TagWith("GetUser").FirstOrDefault(p => p.Id == credential.UserId);
	}

	public Role? GetRole(string credentialTypeCode, string identifier)
	{
		var user = GetUser(credentialTypeCode, identifier);
		if ( user == null )
		{
			return null;
		}

		var role = _dbContext.UserRoles.FirstOrDefault(p =>
			p.User != null && p.User.Id == user.Id && p.TenantId == TenantId);
		if ( role == null )
		{
			return new Role();
		}

		var roleId = role.RoleId;
		return _dbContext.Roles.TagWith("GetRole").FirstOrDefault(p => p.Id == roleId);
	}

	public async Task<Role?> GetRoleAsync(int userId)
	{
		var role =
			await _dbContext.UserRoles.FirstOrDefaultAsync(p =>
				p.User != null && p.User.Id == userId && p.TenantId == TenantId);
		if ( role == null )
		{
			return null;
		}

		var roleId = role.RoleId;
		return await _dbContext.Roles.TagWith("GetRole").FirstOrDefaultAsync(p => p.Id == roleId);
	}

	public Credential? GetCredentialsByUserId(int userId)
	{
		return _dbContext.Credentials
			.TagWith("GetCredentialsByUserId")
			.FirstOrDefault(p => p.UserId == userId);
	}

	private bool IsCacheEnabled()
	{
		// || _appSettings?.AddMemoryCache == false > disabled
		return _cache != null;
	}

	/// <summary>
	///     Add the roles 'User' and 'Administrator' to an empty database (and checks this list)
	/// </summary>
	/// <returns>List of roles in existingRoleNames</returns>
	private List<Role> AddDefaultRoles()
	{
		// User.HasClaim(ClaimTypes.Role, "Administrator") -- > p.Code

		var existingRoleNames = new List<string>
		{
			AccountRoles.AppAccountRoles.User.ToString(),
			AccountRoles.AppAccountRoles.Administrator.ToString()
		};

		var roles = new List<Role>();
		foreach ( var roleName in existingRoleNames )
		{
			var role = _dbContext.Roles
				.TagWith("AddDefaultRoles")
				.FirstOrDefault(p => p.Code != null && p.Code.ToLower().Equals(roleName.ToLower()));

			if ( role == null )
			{
				role = new Role { Code = roleName, Name = roleName };
				_dbContext.Roles.Add(role);
				_dbContext.SaveChanges();
			}

			// Get the Int Ids from the database
			role = _dbContext.Roles.FirstOrDefault(p =>
				p.Code != null && p.Code.ToLower().Equals(roleName.ToLower()));

			roles.Add(role!);
		}

		return roles;
	}

	/// <summary>
	///     The default username is an email-address, this is added as default value to an empty database
	///     (and checks this list)
	/// </summary>
	/// <param name="credentialTypeCode">the type, for example email</param>
	/// <returns></returns>
	internal async Task<CredentialType?> AddDefaultCredentialType(string credentialTypeCode)
	{
		var credentialType = await _dbContext
			.CredentialTypes.TagWith("AddDefaultCredentialType")
			.FirstOrDefaultAsync(p => p.Code!.ToLower()
				.Equals(credentialTypeCode.ToLower()));

		// When not exist add it
		if ( credentialType == null &&
			 credentialTypeCode.Equals("email", StringComparison.CurrentCultureIgnoreCase) )
		{
			credentialType = new CredentialType
			{
				Code = "email",
				Name = "email",
				Position = 1,
				Id = 1
			};
			await _dbContext.CredentialTypes.AddAsync(credentialType);
			await _dbContext.SaveChangesAsync();
		}

		return credentialType;
	}

	/// <summary>
	///     Add one user to cached value
	/// </summary>
	internal async Task AddUserToCache(User user)
	{
		if ( !IsCacheEnabled() )
		{
			return;
		}

		var allUsers = ( await AllUsersAsync() ).Users;
		var index = allUsers.Find(p => p.Id == user.Id);
		if ( allUsers.Exists(p => p.Id == user.Id) && index != null )
		{
			var indexOf = allUsers.IndexOf(index);
			allUsers[indexOf] = user;
		}
		else
		{
			allUsers.Add(user);
		}

		_cache!.Set(AllUsersCacheKey, allUsers,
			new TimeSpan(99, 0, 0));
	}

	/// <summary>
	///     Remove one user from cache
	/// </summary>
	private async Task RemoveUserFromCacheAsync(User user)
	{
		if ( !IsCacheEnabled() )
		{
			return;
		}

		var allUsers = ( await AllUsersAsync() ).Users;
		allUsers.Remove(user);
		_cache!.Set(AllUsersCacheKey, allUsers,
			new TimeSpan(99, 0, 0));
	}

	/// <summary>
	///     AccountRegisterFirstRoleAdmin: Add first user as admin to avoid editing issues editing the
	///     storage location
	///     AccountRolesByEmailRegisterOverwrite: Overwrite the default role with a role from the config
	/// </summary>
	/// <param name="identifier">email address</param>
	/// <param name="user">not any except it item itself</param>
	/// <returns>RoleName in string</returns>
	internal string GetRoleAddToUser(string identifier, User user)
	{
		var roleToAddToUser = _appSettings.AccountRegisterDefaultRole.ToString();

		if ( _appSettings.AccountRegisterFirstRoleAdmin == true &&
			 !_dbContext.Users.Any(p => p != user) )
		{
			return AccountRoles.AppAccountRoles.Administrator.ToString();
		}

		if ( _appSettings.AccountRolesByEmailRegisterOverwrite != null
			 && _appSettings.AccountRolesByEmailRegisterOverwrite
				 .TryGetValue(identifier, out var emailsForConfig) &&
			 AccountRoles.GetAllRoles().Contains(emailsForConfig) )
		{
			return emailsForConfig;
		}

		return roleToAddToUser;
	}

	internal static string CredentialCacheKey(CredentialType credentialType, string? identifier)
	{
		return "credential_" + credentialType.Id + "_" + identifier;
	}

	/// <summary>
	///     Get the credential by cache data
	/// </summary>
	/// <param name="credentialType">email</param>
	/// <param name="identifier">the id</param>
	/// <returns>Credential data object</returns>
	internal Credential? CachedCredential(CredentialType credentialType, string? identifier)
	{
		if ( string.IsNullOrEmpty(identifier) )
		{
			return null;
		}

		var key = CredentialCacheKey(credentialType, identifier);

		// Add caching for credentialType
		if ( IsCacheEnabled() && _cache?.TryGetValue(key,
				out var objectCredentialTypeCode) == true )
		{
			return ( Credential? ) objectCredentialTypeCode;
		}

		var credentialSelect = _dbContext.Credentials.AsNoTracking().TagWith("Credential")
			.Where(c => c.CredentialTypeId == credentialType.Id && c.Identifier == identifier)
			.Select(x =>
				new
				{
					x.Id,
					x.UserId,
					x.CredentialTypeId,
					x.Secret,
					x.Extra,
					x.IterationCount,
					x.Identifier
				}).FirstOrDefault();

		if ( credentialSelect == null )
		{
			return null;
		}

		var credential = new Credential
		{
			Id = credentialSelect.Id,
			UserId = credentialSelect.UserId,
			CredentialTypeId = credentialSelect.CredentialTypeId,
			Secret = credentialSelect.Secret,
			Extra = credentialSelect.Extra,
			IterationCount = credentialSelect.IterationCount,
			Identifier = credentialSelect.Identifier
		};

		if ( IsCacheEnabled() )
		{
			_cache!.Set(key, credential, new TimeSpan(99, 0, 0));
		}

		return credential;
	}

	public async Task TransformToNewIterationAsync(Credential credential, byte[] salt,
		string secret,
		CredentialType credentialType)
	{
		if ( credential.IterationCount == IterationCountType.Iterate100KSha256 )
		{
			return;
		}

		credential.IterationCount = IterationCountType.Iterate100KSha256;
		credential.Secret = Pbkdf2Hasher.ComputeHash(secret, salt);
		_dbContext.Credentials.Update(credential);
		await _dbContext.SaveChangesAsync();
		_cache?.Remove(CredentialCacheKey(credentialType, credential.Identifier));
	}

	internal async Task<ValidateResult> ResetAndSuccess(int accessFailedCount, int userId,
		User? userData)
	{
		if ( accessFailedCount <= 0 )
		{
			return new ValidateResult(userData, true);
		}

		userData = await _dbContext.Users.FindAsync(userId);
		if ( userData == null )
		{
			return new ValidateResult(success: false,
				error: ValidateResultError.UserNotFound);
		}

		userData.LockoutEnabled = false;
		userData.AccessFailedCount = 0;
		userData.LockoutEnd = DateTime.MinValue;
		await _dbContext.SaveChangesAsync();
		await AddUserToCache(userData);

		return new ValidateResult(userData, true);
	}

	internal async Task<ValidateResult> SetLockIfFailedCountIsToHigh(int userId)
	{
		var errorReason = ValidateResultError.SecretNotValid;
		var userData = await _dbContext.Users.FindAsync(userId);
		if ( userData == null )
		{
			return new ValidateResult(success: false,
				error: ValidateResultError.UserNotFound);
		}

		userData.AccessFailedCount++;
		if ( userData.AccessFailedCount >= 3 )
		{
			userData.LockoutEnabled = true;
			userData.AccessFailedCount = 0;
			errorReason = ValidateResultError.Lockout;
			userData.LockoutEnd = DateTime.UtcNow.AddHours(1);
		}

		await _dbContext.SaveChangesAsync();
		await AddUserToCache(userData);
		return new ValidateResult(success: false, error: errorReason);
	}

	internal IEnumerable<Claim> GetUserClaims(User? user)
	{
		if ( user == null || user.Id == 0 )
		{
			return new List<Claim>();
		}

		var email =
			user.Credentials?.FirstOrDefault(p =>
				!string.IsNullOrEmpty(p.Identifier))?.Identifier;

		var claims = new List<Claim>
		{
			new(ClaimTypes.NameIdentifier, user.Id.ToString()),
			new(ClaimTypes.Name, user.Name ?? string.Empty),
			new(ClaimTypes.Email, email ?? string.Empty)
		};

		claims.AddRange(GetUserRoleClaims(user));
		return claims;
	}

	private List<Claim> GetUserRoleClaims(User user)
	{
		var claims = new List<Claim>();
		IEnumerable<int> roleIds = _dbContext.UserRoles.TagWith("GetUserRoleClaims")
			.Where(ur => ur.UserId == user.Id && ur.TenantId == TenantId).Select(ur => ur.RoleId).ToList();

		foreach ( var roleId in roleIds )
		{
			var role = _dbContext.Roles.Find(roleId);
			if ( role?.Code == null )
			{
				continue;
			}

			claims.Add(new Claim(ClaimTypes.Role, role.Code));
			claims.AddRange(GetUserPermissionClaims(role));
		}

		return claims;
	}

	internal IEnumerable<Claim> GetUserPermissionClaims(Role role)
	{
		var claims = new List<Claim>();
		var rolePermissions = _dbContext.RolePermissions.Where(rp => rp.RoleId == role.Id);
		IEnumerable<int> permissionIds = rolePermissions.Select(rp => rp.PermissionId).ToList();

		foreach ( var permissionId in permissionIds )
		{
			var permission = _dbContext.Permissions.Find(permissionId);
			if ( permission?.Code == null )
			{
				continue;
			}

			claims.Add(new Claim("Permission", permission.Code));
		}

		return claims;
	}

	private void AddDefaultPermissions()
	{
		foreach ( var permissionEnum in AllPermissions )
		{
			var permission =
				_dbContext.Permissions.FirstOrDefault(p => p.Code == permissionEnum.ToString());

			if ( permission != null )
			{
				continue;
			}

			permission = new Permission
			{
				Name = permissionEnum.ToString(),
				Code = permissionEnum.ToString(),
				Position = ( int ) permissionEnum
			};
			_dbContext.Permissions.Add(permission);
			_dbContext.SaveChanges();
		}
	}

	private void AddDefaultRolePermissions()
	{
		var existingRolePermissions = new List<KeyValuePair<string, AppPermissions>>
		{
			new(
				AccountRoles.AppAccountRoles.Administrator.ToString(),
				AppPermissions.AppSettingsWrite)
		};

		foreach ( var rolePermissionsDictionary in existingRolePermissions )
		{
			var role = _dbContext.Roles.TagWith("AddDefaultRolePermissions")
				.FirstOrDefault(p => p.Code == rolePermissionsDictionary.Key);
			var permission = _dbContext.Permissions.FirstOrDefault(p =>
				p.Code == rolePermissionsDictionary.Value.ToString());

			if ( permission == null || role == null )
			{
				continue;
			}

			var rolePermission = _dbContext.RolePermissions.FirstOrDefault(p =>
				p.RoleId == role.Id && p.PermissionId == permission.Id);

			if ( rolePermission != null )
			{
				continue;
			}

			rolePermission = new RolePermission { RoleId = role.Id, PermissionId = permission.Id };

			_dbContext.RolePermissions.Add(rolePermission);
			_dbContext.SaveChanges();
		}
	}
}

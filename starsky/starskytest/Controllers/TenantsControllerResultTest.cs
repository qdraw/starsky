using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using starsky.Controllers;
using starsky.foundation.accountmanagement.Models;
using starsky.foundation.accountmanagement.Tenancy;
using starsky.foundation.platform.Tenancy;
using starskytest.FakeMocks;
using starskytest.starsky.foundation.accountmanagement.Tenancy;

namespace starskytest.Controllers;

/// <summary>
///     Each answer of the tenant administration service has its own status code
/// </summary>
[TestClass]
public sealed class TenantsControllerResultTest
{
	private sealed class FakeTenantAdminService(TenantAdminResult result) : ITenantAdminService
	{
		public Task<List<TenantOverviewItem>> ListAsync()
		{
			return Task.FromResult<List<TenantOverviewItem>>([]);
		}

		public Task<TenantAdminResult> CreateAsync(string tenantId, string displayName,
			int creatorUserId, TenantRoots? roots = null)
		{
			return Task.FromResult(result);
		}

		public Task<TenantAdminResult> SetEnabledAsync(string tenantId, bool enabled)
		{
			return Task.FromResult(result);
		}

		public Task<TenantAdminResult> DeleteAsync(string tenantId)
		{
			return Task.FromResult(result);
		}

		public Task<TenantAdminResult> PurgeAsync(string tenantId)
		{
			return Task.FromResult(result);
		}

		public Task<TenantImage?> GetImageAsync(string tenantId)
		{
			return Task.FromResult<TenantImage?>(null);
		}

		public Task<TenantAdminResult> SetImageAsync(string tenantId, byte[] image)
		{
			return Task.FromResult(result);
		}

		public Task<TenantAdminResult> RemoveImageAsync(string tenantId)
		{
			return Task.FromResult(result);
		}

		public Task<TenantFolders?> GetFoldersAsync(string tenantId)
		{
			return Task.FromResult<TenantFolders?>(null);
		}

		public Task<TenantAdminResult> SetFoldersAsync(string tenantId, TenantRoots roots)
		{
			return Task.FromResult(result);
		}
	}

	private static TenantsController Controller(TenantAdminResult result)
	{
		return new TenantsController(null!, new FakeTenantAdminService(result),
			new FakeIUserManger(new UserOverviewModel()), new TenantContext())
		{
			ControllerContext = { HttpContext = new DefaultHttpContext() }
		};
	}

	[TestMethod]
	[DataRow(TenantAdminResult.Ok, 200)]
	[DataRow(TenantAdminResult.NotFound, 404)]
	[DataRow(TenantAdminResult.InvalidId, 400)]
	[DataRow(TenantAdminResult.InvalidFolders, 400)]
	[DataRow(TenantAdminResult.InvalidImage, 400)]
	[DataRow(TenantAdminResult.DefaultTenant, 400)]
	[DataRow(TenantAdminResult.ProvisioningFailed, 500)]
	[DataRow(TenantAdminResult.AlreadyExists, 409)]
	[DataRow(TenantAdminResult.InvalidState, 409)]
	public async Task EveryAction_MapsTheResultToAStatusCode(TenantAdminResult result,
		int expected)
	{
		var controller = Controller(result);

		var results = new[]
		{
			await controller.Create(new CreateTenantRequest("acme", "Acme")),
			await controller.Disable("acme"),
			await controller.Enable("acme"),
			await controller.Delete("acme"),
			await controller.Purge("acme", "acme"),
			await controller.SetImage(),
			await controller.RemoveImage()
		};

		foreach ( var actionResult in results )
		{
			Assert.AreEqual(expected, ( actionResult as IStatusCodeActionResult )?.StatusCode);
		}
	}

	[TestMethod]
	public async Task Purge_WrongConfirmation_BadRequest()
	{
		var result = await Controller(TenantAdminResult.Ok).Purge("acme", "other");

		Assert.AreEqual(400, ( result as IStatusCodeActionResult )?.StatusCode);
	}

	[TestMethod]
	public async Task List_ReturnsJson()
	{
		var result = await Controller(TenantAdminResult.Ok).List();

		Assert.IsInstanceOfType<JsonResult>(result);
	}

	private static readonly byte[] Png =
		[0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3];

	[TestMethod]
	public async Task Image_Upload_ThenServedToAMemberOnly()
	{
		await using var setup = await TenancyTestSetup.Create();
		await using var context = setup.ContextFor("default");
		var owner = ( await setup.UserManagerFor(context, "default")
			.SignUpAsync("o", "email", "owner@x.nl", "password-1234") ).User!.Id;
		var admin = new TenantAdminService(context, setup.Registry, setup.SettingsProvider,
			new FakeIWebLogger(), null, setup.AppSettings);
		await admin.CreateAsync("acme", "Acme", owner);
		var tenant = new TenantContext();
		tenant.SetTenant("acme", false);
		var controller = new TenantsController(new TenantMembershipService(context), admin,
			new FakeIUserManger(new UserOverviewModel()), tenant)
		{
			ControllerContext = { HttpContext = new DefaultHttpContext() }
		};
		controller.Request.Body = new MemoryStream(Png);

		Assert.AreEqual(200,
			( await controller.SetImage() as IStatusCodeActionResult )?.StatusCode);

		// the fake user manager is user 1: the owner and a platform administrator
		var served = await controller.Image("acme") as FileContentResult;
		Assert.AreEqual("image/png", served?.ContentType);
		Assert.IsInstanceOfType<NotFoundResult>(await controller.Image("none"));
		await controller.RemoveImage();
		Assert.IsInstanceOfType<NotFoundResult>(await controller.Image("acme"));
	}
}

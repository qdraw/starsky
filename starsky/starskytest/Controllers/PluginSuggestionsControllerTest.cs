using System.Collections.Generic;
using System.Reflection;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using starsky.Controllers;
using starsky.foundation.platform.Models;
using starsky.foundation.plugins.Models;
using starsky.foundation.plugins.Services;

namespace starskytest.Controllers;

[TestClass]
public sealed class PluginSuggestionsControllerTest
{
	private static readonly string[] Beach = ["beach"];

	[TestMethod]
	public void Controller_RequiresAuthorization()
	{
		Assert.IsNotNull(typeof(PluginSuggestionsController).GetCustomAttribute<AuthorizeAttribute>());
	}

	[TestMethod]
	[DataRow("")]
	[DataRow("   ")]
	public void Suggestions_EmptyPath_BadRequest(string f)
	{
		var controller = new PluginSuggestionsController(new PluginSuggestionStore(new AppSettings()));

		Assert.IsInstanceOfType<BadRequestObjectResult>(controller.Suggestions(f));
	}

	[TestMethod]
	public void Suggestions_PathTooLong_BadRequest()
	{
		var controller = new PluginSuggestionsController(new PluginSuggestionStore(new AppSettings()));

		Assert.IsInstanceOfType<BadRequestObjectResult>(
			controller.Suggestions("/" + new string('a', 2000)));
	}

	[TestMethod]
	public void Suggestions_None_ReturnsEmptyList()
	{
		var controller = new PluginSuggestionsController(new PluginSuggestionStore(new AppSettings()));

		var result = controller.Suggestions("/a.jpg") as JsonResult;

		var list = result?.Value as IReadOnlyList<PluginSuggestion>;
		Assert.IsNotNull(list);
		Assert.IsEmpty(list);
	}

	[TestMethod]
	public void Suggestions_ReturnsStoredSuggestions()
	{
		var store = new PluginSuggestionStore(new AppSettings());
		store.TryBegin("p", "1.0.0", "H1", "/a.jpg");
		store.Complete("p", "H1", ["beach"]);
		var controller = new PluginSuggestionsController(store);

		var result = controller.Suggestions(" /a.jpg ") as JsonResult;

		var list = ( IReadOnlyList<PluginSuggestion> ) result!.Value!;
		Assert.HasCount(1, list);
		Assert.AreSequenceEqual(Beach, list[0].Tags);
	}
}

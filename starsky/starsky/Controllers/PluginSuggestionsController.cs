using System.Collections.Generic;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using starsky.foundation.plugins.Interfaces;
using starsky.foundation.plugins.Models;

namespace starsky.Controllers;

[Authorize]
public sealed class PluginSuggestionsController(IPluginSuggestionStore store) : Controller
{
	private const int MaxPathLength = 1024;

	/// <summary>
	///     Tags that plugins suggested for a photo after it was imported.
	///     Read only. This is where the suggestions are when `Plugins.WriteTagsToPhoto` is false
	///     (then nothing is written to the database or the file). They are kept in memory for a
	///     limited time and are gone after a restart. With WriteTagsToPhoto on, the tags are in the
	///     SuggestedTags and Tags fields of the photo.
	/// </summary>
	/// <param name="f">subPath filepath to the photo, for example /2024/01/photo.jpg</param>
	/// <returns>suggestions per plugin, an empty list when there are none (yet)</returns>
	/// <response code="200">list of suggestions</response>
	/// <response code="400">parameter `f` is empty or too long</response>
	/// <response code="401">User unauthorized</response>
	[HttpGet("/api/plugins/suggestions")]
	[Produces("application/json")]
	[ProducesResponseType(typeof(List<PluginSuggestion>), 200)]
	[ProducesResponseType(typeof(string), 400)]
	public IActionResult Suggestions(string f)
	{
		if ( string.IsNullOrWhiteSpace(f) || f.Length > MaxPathLength )
		{
			return BadRequest("Parameter `f` is missing or too long");
		}

		return Json(store.GetByFilePath(f.Trim()));
	}
}

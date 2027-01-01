using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Xml;
using System.Xml.Linq;
using starsky.foundation.platform.Helpers;
using starsky.foundation.platform.Interfaces;
using starsky.foundation.storage.Helpers;
using starsky.foundation.storage.Interfaces;

namespace starsky.foundation.writemeta.Helpers;

/// <summary>
///     Removes a keyword from an xmp sidecar file, without the need for ExifTool
/// </summary>
public sealed class XmpSidecarKeywordRemover
{
	private readonly IStorage _iStorage;
	private readonly IWebLogger _logger;

	public XmpSidecarKeywordRemover(IStorage iStorage, IWebLogger logger)
	{
		_iStorage = iStorage;
		_logger = logger;
	}

	/// <summary>
	///     Only for file types that read their tags from a sidecar. Other types (e.g. jpg) don't
	///     own the sidecar next to them: it belongs to the raw file with the same name.
	/// </summary>
	/// <param name="subPath">path of the file, not of the sidecar</param>
	/// <param name="keyword">keyword to remove</param>
	/// <returns>completed task</returns>
	public async Task RemoveAsync(string subPath, string keyword)
	{
		var xmpSubPath = ExtensionRolesHelper.ReplaceExtensionWithXmp(subPath);
		if ( !ExtensionRolesHelper.IsExtensionForceXmp(subPath) ||
			 !_iStorage.ExistFile(xmpSubPath) )
		{
			return;
		}

		var xmp = await StreamToStringHelper.StreamToStringAsync(
			_iStorage.ReadStream(xmpSubPath));

		XDocument document;
		try
		{
			document = XDocument.Parse(xmp, LoadOptions.PreserveWhitespace);
		}
		catch ( XmlException exception )
		{
			_logger.LogInformation(
				$"[XmpSidecarKeywordRemover] non valid xml {xmpSubPath}: {exception.Message}");
			return;
		}

		// trim: ExifToolCmdHelper writes a space after the last keyword
		var keywords = document.Descendants()
			.Where(p => p.Name.LocalName == "li" && p.Value.Trim() == keyword &&
						p.Ancestors().Any(a => a.Name.LocalName == "subject"))
			.ToList();
		if ( keywords.Count == 0 )
		{
			return;
		}

		keywords.ForEach(p => p.Remove());

		using var stream = new MemoryStream(
			// ToString leaves out the xml declaration
			Encoding.UTF8.GetBytes(document.Declaration +
								   document.ToString(SaveOptions.DisableFormatting)));
		await _iStorage.WriteStreamAsync(stream, xmpSubPath);
	}
}

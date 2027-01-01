using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Xml.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using starsky.foundation.storage.Helpers;
using starsky.foundation.writemeta.Helpers;
using starskytest.FakeMocks;

namespace starskytest.starsky.foundation.writemeta.Helpers;

[TestClass]
public sealed class XmpSidecarKeywordRemoverTest
{
	private const string Xmp =
		"<x:xmpmeta xmlns:x='adobe:ns:meta/'>" +
		"<rdf:RDF xmlns:rdf='http://www.w3.org/1999/02/22-rdf-syntax-ns#'>" +
		"<rdf:Description rdf:about='' xmlns:dc='http://purl.org/dc/elements/1.1/'>" +
		"<dc:creator><rdf:Seq><rdf:li>!delete!</rdf:li></rdf:Seq></dc:creator>" +
		"<dc:subject><rdf:Bag><rdf:li>!delete!</rdf:li><rdf:li>holiday</rdf:li></rdf:Bag>" +
		"</dc:subject></rdf:Description></rdf:RDF></x:xmpmeta>";

	private static async Task<string> Remove(string subPath, string xmp)
	{
		var storage = new FakeIStorage(["/"], [subPath, "/test.xmp"],
			new List<byte[]> { System.Array.Empty<byte>(), Encoding.UTF8.GetBytes(xmp) });

		await new XmpSidecarKeywordRemover(storage, new FakeIWebLogger())
			.RemoveAsync(subPath, "!delete!");

		return await StreamToStringHelper.StreamToStringAsync(storage.ReadStream("/test.xmp"));
	}

	[TestMethod]
	public async Task RemoveAsync_OnlyRemovesFromSubject()
	{
		var result = await Remove("/test.dng", Xmp);

		var keywords = XDocument.Parse(result).Descendants()
			.Where(p => p.Name.LocalName == "li").Select(p => p.Value);
		// the first item is the creator
		Assert.AreEqual("!delete!,holiday", string.Join(",", keywords));
	}

	/// <summary>
	///     Starsky's ExifTool command adds a space after the last keyword
	/// </summary>
	[TestMethod]
	public async Task RemoveAsync_KeywordWithTrailingSpace_IsRemoved()
	{
		var result = await Remove("/test.dng",
			Xmp.Replace("<rdf:li>!delete!</rdf:li><rdf:li>holiday</rdf:li>",
				"<rdf:li>holiday</rdf:li><rdf:li>!delete! </rdf:li>"));

		var keywords = XDocument.Parse(result).Descendants()
			.Where(p => p.Name.LocalName == "li").Select(p => p.Value);
		// the first item is the creator
		Assert.AreEqual("!delete!,holiday", string.Join(",", keywords));
	}

	[TestMethod]
	public async Task RemoveAsync_KeepsXmlDeclaration()
	{
		const string declaration = "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n";

		var result = await Remove("/test.dng", declaration + Xmp);

		// the line ending after it depends on the platform
		Assert.StartsWith(declaration.TrimEnd(), result);
	}

	[TestMethod]
	public async Task RemoveAsync_KeywordNotInSubject_IsUnchanged()
	{
		var xmp = Xmp.Replace("<rdf:li>!delete!</rdf:li><rdf:li>holiday</rdf:li>",
			"<rdf:li>holiday</rdf:li>");

		var result = await Remove("/test.dng", xmp);

		Assert.AreEqual(xmp, result);
	}

	[TestMethod]
	public async Task RemoveAsync_SidecarOfOtherFile_IsUnchanged()
	{
		var result = await Remove("/test.jpg", Xmp);

		Assert.AreEqual(Xmp, result);
	}

	[TestMethod]
	public async Task RemoveAsync_InvalidXml_IsUnchanged()
	{
		var result = await Remove("/test.dng", "<not-xml");

		Assert.AreEqual("<not-xml", result);
	}
}

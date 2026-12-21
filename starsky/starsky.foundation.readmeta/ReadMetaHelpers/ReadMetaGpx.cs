using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Xml;
using GeoTimeZone;
using starsky.foundation.database.Models;
using starsky.foundation.platform.Helpers;
using starsky.foundation.platform.Interfaces;
using starsky.foundation.readmeta.Models;
using starsky.foundation.storage.Helpers;

namespace starsky.foundation.readmeta.ReadMetaHelpers;

public sealed class ReadMetaGpx
{
	private const string GpxXmlNameSpaceName = "http://www.topografix.com/GPX/1/1";
	private static readonly string[] GpxDateTimeFormats =
	[
		"yyyy-MM-ddTHH:mm:ssZ",
		"yyyy-MM-ddTHH:mm:ss.FFFFFFFZ",
		"yyyy-MM-ddTHH:mm:sszzz",
		"yyyy-MM-ddTHH:mm:ss.FFFFFFFzzz"
	];

	private static readonly Regex DeclaredPrefixRegex =
		new(@"xmlns:([A-Za-z_][\w.\-]*)\s*=", RegexOptions.Compiled,
			TimeSpan.FromSeconds(5));

	private static readonly Regex UsedPrefixRegex =
		new(@"</?([A-Za-z_][\w.\-]*):[A-Za-z_]", RegexOptions.Compiled,
			TimeSpan.FromSeconds(5));

	private readonly IWebLogger _logger;

	public ReadMetaGpx(IWebLogger logger)
	{
		_logger = logger;
	}

	public async Task<FileIndexItem> ReadGpxFromFileReturnAfterFirstFieldAsync(Stream? stream,
		string subPath, bool useLocal = true)
	{
		if ( stream == null )
		{
			var returnItem = new FileIndexItem(subPath)
			{
				Status = FileIndexItem.ExifStatus.OperationNotSupported
			};
			return returnItem;
		}

		var readGpxFile = await ReadGpxFileAsync(stream, null, 1);

		if ( readGpxFile.Count == 0 )
		{
			_logger.LogInformation($"[ReadMetaGpx] SystemXmlXmlException for {subPath}");
			return new FileIndexItem(subPath)
			{
				Tags = "SystemXmlXmlException",
				ColorClass = ColorClassParser.Color.None
			};
		}

		var latitude = readGpxFile[0].Latitude;
		var longitude = readGpxFile[0].Longitude;
		var altitude = readGpxFile[0].Altitude;

		return new FileIndexItem(subPath)
		{
			Title = readGpxFile[0].Title,
			DateTime = ConvertDateTime(readGpxFile[0].DateTime, useLocal, latitude, longitude),
			Latitude = latitude,
			Longitude = longitude,
			LocationAltitude = altitude,
			ColorClass = ColorClassParser.Color.None,
			ImageFormat = ExtensionRolesHelper.ImageFormat.gpx
		};
	}

	internal static DateTime ConvertDateTime(DateTime dateTime, bool useLocal,
		double latitude, double longitude)
	{
		if ( !useLocal )
		{
			return dateTime;
		}

		var localTimeZoneNameResult = TimeZoneLookup
			.GetTimeZone(latitude, longitude).Result;
		var localTimeZone =
			TimeZoneInfo.FindSystemTimeZoneById(localTimeZoneNameResult);
		return TimeZoneInfo.ConvertTimeFromUtc(dateTime, localTimeZone);
	}

	internal static string GetTrkName(XmlNode? gpxDoc, XmlNamespaceManager namespaceManager)
	{
		var trkNodeList = gpxDoc?.SelectNodes("//x:trk", namespaceManager);
		if ( trkNodeList == null )
		{
			return string.Empty;
		}

		var trkName = new StringBuilder();
		foreach ( XmlElement node in trkNodeList )
		{
			foreach ( XmlElement childNode in node.ChildNodes )
			{
				if ( childNode.Name != "name" )
				{
					continue;
				}

				trkName.Append(childNode.InnerText);
				return trkName.ToString();
			}
		}

		return string.Empty;
	}

	/// <summary>
	///     Read full gpx file, or return after trackPoint
	/// </summary>
	/// <param name="stream"></param>
	/// <param name="geoList"></param>
	/// <param name="returnAfter">default complete file, but can be used to read only the first point</param>
	/// <returns></returns>
	public async Task<List<GeoListItem>> ReadGpxFileAsync(Stream stream,
		List<GeoListItem>? geoList = null, int returnAfter = int.MaxValue)
	{
		geoList ??= new List<GeoListItem>();

		// Some files are having problems with gpxDoc.Load()
		// Stream is disposed in the StreamToStringHelper
		var fileString = await StreamToStringHelper.StreamToStringAsync(stream);

		try
		{
			return ParseGpxString(fileString, geoList, returnAfter);
		}
		catch ( XmlException e )
		{
			_logger.LogInformation($"XmlException for {e}");
			return geoList;
		}
	}

	/// <summary>
	///     Read the track points per segment (trkseg), so a line can be drawn per segment
	/// </summary>
	/// <param name="stream">gpx file, disposed after reading</param>
	/// <param name="subPathForLogging">only used to name the file in the log when parsing fails</param>
	/// <returns>one list per segment, empty segments are skipped</returns>
	public async Task<List<List<GeoListItem>>> ReadGpxSegmentsAsync(Stream stream,
		string? subPathForLogging = null)
	{
		var fileString = await StreamToStringHelper.StreamToStringAsync(stream);
		try
		{
			return ParseGpxSegments(fileString);
		}
		catch ( Exception e ) when ( e is XmlException or FormatException )
		{
			_logger.LogInformation($"[ReadMetaGpx] segments exception for {subPathForLogging}: {e.Message}");
			return [];
		}
	}

	private static List<List<GeoListItem>> ParseGpxSegments(string fileString)
	{
		var gpxDoc = ParseXml(fileString);
		var namespaceManager = new XmlNamespaceManager(gpxDoc.NameTable);
		namespaceManager.AddNamespace("x", GpxXmlNameSpaceName);

		var segments = new List<List<GeoListItem>>();
		// XmlNode.SelectNodes never returns null on a loaded document; it returns an empty list
		var segmentNodes = gpxDoc.SelectNodes("//x:trk/x:trkseg", namespaceManager)!;

		foreach ( XmlElement segmentNode in segmentNodes )
		{
			var points = new List<GeoListItem>();
			var pointNodes = segmentNode.SelectNodes("x:trkpt", namespaceManager);
			if ( pointNodes == null )
			{
				continue;
			}

			foreach ( XmlElement pointNode in pointNodes )
			{
				points.Add(ParseTrackPoint(pointNode, string.Empty));
			}

			if ( points.Count > 0 )
			{
				segments.Add(points);
			}
		}

		return segments;
	}

	private static GeoListItem ParseTrackPoint(XmlElement node, string title)
	{
		var longitude = double.Parse(node.GetAttribute("lon"),
			NumberStyles.Currency, CultureInfo.InvariantCulture);
		var latitude = double.Parse(node.GetAttribute("lat"),
			NumberStyles.Currency, CultureInfo.InvariantCulture);

		var dateTime = DateTime.MinValue;
		var elevation = 0d;

		foreach ( XmlElement childNode in node.ChildNodes )
		{
			if ( childNode.Name == "ele" )
			{
				elevation = double.Parse(childNode.InnerText, CultureInfo.InvariantCulture);
			}

			if ( childNode.Name != "time" )
			{
				continue;
			}

			// 2018-08-21T19:15:41Z or with fractional seconds (Komoot): 2026-11-09T12:27:22.001Z
			DateTime.TryParseExact(childNode.InnerText, GpxDateTimeFormats,
				CultureInfo.InvariantCulture,
				DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal,
				out dateTime);

			dateTime = DateTime.SpecifyKind(dateTime, DateTimeKind.Utc);
		}

		return new GeoListItem
		{
			Title = title,
			DateTime = dateTime,
			Latitude = latitude,
			Longitude = longitude,
			Altitude = elevation
		};
	}

	/// <summary>
	///     Parse XML as XmlDocument
	/// </summary>
	/// <param name="fileString">input as string</param>
	/// <returns>parsed xml document</returns>
	internal static XmlDocument ParseXml(string fileString)
	{
		var gpxDoc = new XmlDocument();
		try
		{
			gpxDoc.LoadXml(fileString);
			return gpxDoc;
		}
		catch ( XmlException )
		{
			// Some apps (e.g. TrailTrackr) use extension prefixes like gpxtpx: without
			// declaring them. Strict parsers reject that, but the track points are fine.
			var undeclared = FindUndeclaredPrefixes(fileString);
			if ( undeclared.Count == 0 )
			{
				throw;
			}

			var nameTable = new NameTable();
			var nsManager = new XmlNamespaceManager(nameTable);
			foreach ( var prefix in undeclared )
			{
				nsManager.AddNamespace(prefix, $"urn:starsky:undeclared:{prefix}");
			}

			var context = new XmlParserContext(nameTable, nsManager, null, XmlSpace.None);
			var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit };
			using var stringReader = new StringReader(fileString);
			using var reader = XmlReader.Create(stringReader, settings, context);
			var retryDoc = new XmlDocument();
			retryDoc.Load(reader);
			return retryDoc;
		}
	}

	private static HashSet<string> FindUndeclaredPrefixes(string fileString)
	{
		var declared = new HashSet<string>(StringComparer.Ordinal) { "xml", "xmlns" };
		foreach ( Match match in DeclaredPrefixRegex.Matches(fileString) )
		{
			declared.Add(match.Groups[1].Value);
		}

		var undeclared = new HashSet<string>(StringComparer.Ordinal);
		foreach ( Match match in UsedPrefixRegex.Matches(fileString) )
		{
			var prefix = match.Groups[1].Value;
			if ( !declared.Contains(prefix) )
			{
				undeclared.Add(prefix);
			}
		}

		return undeclared;
	}

	/// <summary>
	///     Parse the gpx string
	/// </summary>
	/// <param name="fileString">string with xml</param>
	/// <param name="geoList">object to add</param>
	/// <param name="returnAfter">return after number of values; default return all</param>
	/// <returns></returns>
	private static List<GeoListItem> ParseGpxString(string fileString,
		List<GeoListItem>? geoList = null,
		int returnAfter = int.MaxValue)
	{
		var gpxDoc = ParseXml(fileString);

		var namespaceManager = new XmlNamespaceManager(gpxDoc.NameTable);
		namespaceManager.AddNamespace("x", GpxXmlNameSpaceName);

		// XmlNode.SelectNodes never returns null on a loaded document; it returns an empty list
		var nodeList = gpxDoc.SelectNodes("//x:trkpt", namespaceManager)!;

		geoList ??= new List<GeoListItem>();

		var title = GetTrkName(gpxDoc, namespaceManager);

		var count = 0;
		foreach ( XmlElement node in nodeList )
		{
			geoList.Add(ParseTrackPoint(node, title));

			if ( returnAfter == count )
			{
				return geoList;
			}

			count++;
		}

		return geoList;
	}
}

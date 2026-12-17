using System;
using System.Collections.Generic;
using System.Linq;

namespace starsky.foundation.rawdecode.Processing;

/// <summary>
///     Colour matrices for formats that carry none (CR2, ARW). Each maps white balanced camera RGB
///     to linear sRGB, rows summing to 1. Values are fitted against reference renderings of sample
///     files, see the readme for how to add a camera.
/// </summary>
internal static class CameraProfiles
{
	private static readonly Dictionary<string, double[]> Profiles = new(StringComparer.Ordinal)
	{
		// <generated-profiles>
		["canon|"] = [1.5154, -0.3048, -0.2106, -0.1707, 1.1207, 0.0499, -0.1733, -0.0966, 1.2699],
		["canon|canoneos1dx"] = [1.3333, -0.1929, -0.1403, -0.2473, 1.2055, 0.0418, -0.2266, -0.1129, 1.3394],
		["canon|canoneos20d"] = [1.4655, -0.2790, -0.1865, -0.1601, 1.1122, 0.0479, -0.2165, -0.1492, 1.3657],
		["canon|canoneos400ddigital"] = [1.5182, -0.3078, -0.2104, -0.1688, 1.1194, 0.0494, -0.1727, -0.0963, 1.2690],
		["canon|canoneos5dmarkii"] = [1.5619, -0.3333, -0.2286, -0.1585, 1.1056, 0.0529, -0.1967, -0.1149, 1.3116],
		["canon|canoneos5dmarkiv"] = [1.5287, -0.3127, -0.2160, -0.1662, 1.1172, 0.0490, -0.1953, -0.1055, 1.3008],
		["canon|canoneos6d"] = [1.5652, -0.3559, -0.2094, -0.1652, 1.1203, 0.0449, -0.1895, -0.1523, 1.3418],
		["canon|canoneos7d"] = [1.4420, -0.2505, -0.1915, -0.1902, 1.1349, 0.0554, -0.1640, -0.1094, 1.2733],
		["sony|"] = [1.2596, -0.1203, -0.1393, -0.0535, 1.0549, -0.0014, -0.2933, -0.1346, 1.4280],
		["sony|dslra700"] = [1.2958, -0.1345, -0.1613, -0.0513, 1.0455, 0.0058, -0.3266, -0.1618, 1.4884],
		["sony|ilce3000"] = [1.1868, -0.1013, -0.0855, -0.0521, 1.0574, -0.0053, -0.2791, -0.1839, 1.4630],
		["sony|ilce5100"] = [1.2934, -0.1036, -0.1898, -0.1254, 1.1090, 0.0164, -0.2897, -0.1062, 1.3959],
		["sony|ilce6000"] = [1.2905, -0.1198, -0.1707, -0.0573, 1.0562, 0.0012, -0.3286, -0.1362, 1.4648],
		["sony|ilce6300"] = [1.2982, -0.1306, -0.1676, -0.0552, 1.0484, 0.0068, -0.3053, -0.1498, 1.4551],
		["sony|ilce6600"] = [1.2053, -0.0922, -0.1131, -0.0638, 1.0680, -0.0041, -0.2994, -0.1512, 1.4506],
		["sony|ilce6700"] = [1.4231, -0.2333, -0.1897, -0.0294, 1.0218, 0.0076, -0.3981, -0.2197, 1.6178],
		["sony|ilce7m4"] = [1.2330, -0.0910, -0.1420, -0.0681, 1.0654, 0.0026, -0.3173, -0.1494, 1.4668],
		["sony|ilce7rm3"] = [1.1992, -0.0814, -0.1178, -0.0749, 1.0785, -0.0036, -0.3147, -0.1469, 1.4617],
		["sony|ilce7rm5"] = [1.3299, -0.1623, -0.1676, -0.0415, 1.0347, 0.0068, -0.3831, -0.2153, 1.5984],
		["sony|ilce7sm3"] = [1.2440, -0.1132, -0.1308, -0.0551, 1.0589, -0.0037, -0.2904, -0.1320, 1.4224],
		["sony|ilce9m2"] = [1.3703, -0.1624, -0.2079, -0.0583, 1.0749, -0.0166, -0.1459, 0.0101, 1.1358],
		["sony|slta33"] = [1.2781, -0.1301, -0.1480, -0.0580, 1.0567, 0.0014, -0.3049, -0.1477, 1.4526],
		["sony|slta58"] = [1.2216, -0.1041, -0.1176, -0.0556, 1.0592, -0.0035, -0.3342, -0.1736, 1.5078],
		["sony|slta99v"] = [1.2877, -0.1481, -0.1396, -0.0449, 1.0459, -0.0010, -0.2814, -0.1443, 1.4257],
		["nikon|"] = [1.2447, -0.0706, -0.1741, -0.0356, 1.0187, 0.0169, -0.2711, -0.0805, 1.3516],
		["nikon|nikon1v1"] = [1.2901, -0.0931, -0.1970, -0.0252, 1.0008, 0.0243, -0.3703, -0.1507, 1.5210],
		["nikon|nikond3100"] = [1.2621, -0.0918, -0.1703, -0.0403, 1.0267, 0.0137, -0.3447, -0.1380, 1.4827],
		["fujifilm|"] = [1.3384, -0.2059, -0.1325, -0.0564, 1.0769, -0.0206, -0.3277, -0.2271, 1.5549],
		["fujifilm|xh2s"] = [1.6799, -0.5506, -0.1293, -0.1459, 1.1618, -0.0159, -0.0296, -0.6475, 1.6771],
		["olympus|"] = [1.0926, -0.1335, 0.0409, -0.0349, 1.0805, -0.0456, -0.0109, -0.2606, 1.2715],
		["olympus|e1"] = [1.0917, -0.1234, 0.0317, -0.0324, 1.0781, -0.0457, 0.0130, -0.2632, 1.2502],
		["olympus|e520"] = [1.0773, -0.1560, 0.0787, -0.0628, 1.1254, -0.0626, -0.0137, -0.3259, 1.3397],
		["olympus|ep3"] = [1.1360, -0.1416, 0.0056, -0.0388, 1.0827, -0.0439, -0.0462, -0.2298, 1.2760],
		["panasonic|"] = [1.5725, -0.3600, -0.2125, -0.1843, 1.1433, 0.0409, -0.1233, -0.1191, 1.2424],
		["panasonic|dcgh5m2"] = [1.5628, -0.3579, -0.2049, -0.1834, 1.1450, 0.0384, -0.1208, -0.1175, 1.2382],
		["panasonic|dcs1r"] = [1.5686, -0.3566, -0.2120, -0.1848, 1.1458, 0.0389, -0.1198, -0.1107, 1.2306],
		["panasonic|dctz200d"] = [1.4598, -0.3469, -0.1130, -0.1584, 1.1525, 0.0059, -0.1614, -0.1423, 1.3038],
		["panasonic|dmcfz100"] = [1.6170, -0.3852, -0.2318, -0.1801, 1.1410, 0.0391, -0.1278, -0.1065, 1.2344],
		["panasonic|dmcgf1"] = [1.5655, -0.3758, -0.1897, -0.1747, 1.1491, 0.0256, -0.1629, -0.1549, 1.3178],
		["panasonic|dmcgf5"] = [1.5592, -0.3482, -0.2110, -0.2073, 1.1688, 0.0384, -0.1441, -0.1061, 1.2502],
		["panasonic|dmcgx7"] = [1.5969, -0.3610, -0.2359, -0.2151, 1.1619, 0.0532, -0.1104, -0.1384, 1.2488],
		["pentax|"] = [1.7590, -0.7234, -0.0356, -0.2246, 1.2261, -0.0014, -0.1609, -0.1990, 1.3600],
		["pentax|pentaxistdl"] = [1.9281, -0.8829, -0.0452, -0.1846, 1.1779, 0.0066, -0.2268, -0.3240, 1.5508],
		["pentax|pentaxk3"] = [1.7021, -0.6557, -0.0464, -0.2735, 1.2719, 0.0016, -0.2019, -0.2087, 1.4106],
		// </generated-profiles>
	};

	/// <summary>
	///     Bayer phase of the cropped image for models where it cannot be inferred reliably from a
	///     single photo (a strongly coloured scene fools the white balance check). 0 = red,
	///     1 = green, 2 = blue, row-major 2x2.
	/// </summary>
	private static readonly Dictionary<string, byte[]> CfaPhases = new(StringComparer.Ordinal)
	{
		["canon|canoneos5dmarkii"] = [1, 2, 0, 1],
		["canon|canoneos7d"] = [1, 2, 0, 1],
		// The frame is GBRG; after the 20,17 crop of the active area this is what is left
		["canon|canonpowershotg10"] = [0, 1, 1, 2]
	};

	public static byte[]? FindCfa(string make, string model) =>
		CfaPhases.TryGetValue(Key(make, model), out var cfa) ? ( byte[] ) cfa.Clone() : null;

	/// <summary>Make and model are matched case-insensitively, ignoring spaces and punctuation</summary>
	public static double[]? Find(string make, string model)
	{
		if ( Profiles.TryGetValue(Key(make, model), out var matrix) )
		{
			return matrix;
		}

		// Measured matrices from LibRaw beat the brand wide fit for models without a sample photo
		return FindLibRaw(make, model) ??
			   ( Profiles.TryGetValue(Key(make, "*"), out var brand) ? brand : null );
	}

	/// <summary>
	///     LibRaw matches the model by prefix, first row of the brand wins. The model may or may not
	///     start with the brand ("Canon EOS 5D" versus "EOS 5D"), so both spellings are tried.
	/// </summary>
	private static double[]? FindLibRaw(string make, string model)
	{
		var key = Key(make, model).Split('|');
		var brand = key[0];
		var plain = key[1];
		var withoutBrand = plain.StartsWith(brand, StringComparison.Ordinal)
			? plain[brand.Length..]
			: plain;
		foreach ( var (rowBrand, prefix, matrix) in LibRawCameraProfiles.Table )
		{
			if ( rowBrand == brand && prefix.Length > 0 &&
				 ( plain.StartsWith(prefix, StringComparison.Ordinal) ||
				   withoutBrand.StartsWith(prefix, StringComparison.Ordinal) ) )
			{
				return matrix;
			}
		}

		return null;
	}

	private static readonly string[] BrandNoise =
		["corporation", "imagingcorp", "imaging", "company", "ltd", "corp"];

	internal static string Key(string make, string model)
	{
		static string Clean(string value)
		{
			return new string(value.Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant)
				.ToArray());
		}

		// "NIKON CORPORATION", "OLYMPUS IMAGING CORP." and "Panasonic" are brands, the rest is noise
		var brand = Clean(make);
		foreach ( var noise in BrandNoise )
		{
			var stripped = brand.Replace(noise, string.Empty);
			if ( stripped.Length > 0 )
			{
				brand = stripped;
			}
		}

		return brand + "|" + Clean(model);
	}
}

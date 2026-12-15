using System;
using System.Threading.Tasks;

namespace starsky.foundation.heifdecode.Color;

/// <summary>YCbCr to 8-bit RGB (H.273 matrix coefficients), 4:2:0 and 4:2:2 chroma upsampled bilinearly</summary>
internal static class ColourConverter
{
	/// <summary>Kr and Kb of the matrix_coefficients values that make sense for 4:2:0 and 4:0:0</summary>
	public static (double Kr, double Kb) Coefficients(int matrixCoefficients, int height)
	{
		return matrixCoefficients switch
		{
			1 => (0.2126, 0.0722),
			4 => (0.30, 0.11),
			5 or 6 => (0.299, 0.114),
			7 => (0.212, 0.087),
			9 or 10 => (0.2627, 0.0593),
			2 => height >= 720 ? (0.2126, 0.0722) : (0.299, 0.114), // unspecified: the usual HD/SD split
			_ => throw new NotSupportedException($"matrix_coefficients {matrixCoefficients}")
		};
	}

	/// <summary>Interleaved R,G,B bytes</summary>
	public static byte[] ToRgb(YuvImage image, ColourDescription colour)
	{
		var rgb = new byte[checked(image.Width * image.Height * 3)];
		var lumaLut = BuildLut(image.BitDepthLuma, colour.FullRange, false);
		if ( !image.HasChroma )
		{
			for ( var i = 0; i < image.Y.Length; i++ )
			{
				var v = ToByte(lumaLut[image.Y[i]]);
				rgb[i * 3] = rgb[( i * 3 ) + 1] = rgb[( i * 3 ) + 2] = v;
			}

			return rgb;
		}

		var (kr, kb) = Coefficients(colour.MatrixCoefficients, image.Height);
		var kg = 1 - kr - kb;
		var crToR = 2 * ( 1 - kr );
		var cbToB = 2 * ( 1 - kb );
		var factors = new ChromaFactors(( float ) crToR, ( float ) ( cbToB * kb / kg ),
			( float ) ( crToR * kr / kg ), ( float ) cbToB);
		var chromaLut = BuildLut(image.BitDepthChroma, colour.FullRange, true);
		var cb = image.Cb!;
		var cr = image.Cr!;
		const int rowsPerBlock = 32;
		Parallel.For(0, ( image.Height + rowsPerBlock - 1 ) / rowsPerBlock, block =>
		{
			var cbRow = new float[image.ChromaWidth];
			var crRow = new float[image.ChromaWidth];
			var lastRow = Math.Min(image.Height, ( block + 1 ) * rowsPerBlock);
			for ( var y = block * rowsPerBlock; y < lastRow; y++ )
			{
				HeifDeadline.Check();
				BlendChromaRows(image, chromaLut, cb, cbRow, y);
				BlendChromaRows(image, chromaLut, cr, crRow, y);
				ConvertRow(image, lumaLut, factors, cbRow, crRow, y, rgb);
			}
		});

		return rgb;
	}

	private readonly record struct ChromaFactors(float CrToR, float CbToG, float CrToG, float CbToB);

	/// <summary>
	///     Vertical half of the chroma upsampling: chroma rows sit half a luma row below the row
	///     they are listed with, so each luma row mixes its nearest chroma row (3/4) with the next
	///     nearest one (1/4).
	/// </summary>
	private static void BlendChromaRows(YuvImage image, float[] lut, ushort[] plane, float[] target, int y)
	{
		var cw = image.ChromaWidth;
		if ( image.ChromaSubHeight == 1 )
		{
			// 4:2:2: every luma row has a chroma row of its own, only the horizontal blend remains
			for ( var i = 0; i < cw; i++ )
			{
				target[i] = lut[plane[( y * cw ) + i]];
			}

			return;
		}

		var near = y >> 1;
		var far = Math.Clamp(( y & 1 ) == 0 ? near - 1 : near + 1, 0, image.ChromaHeight - 1);
		for ( var i = 0; i < cw; i++ )
		{
			target[i] = ( 0.75f * lut[plane[( near * cw ) + i]] ) + ( 0.25f * lut[plane[( far * cw ) + i]] );
		}
	}

	/// <summary>Horizontal half of the upsampling and the matrix, for one luma row</summary>
	private static void ConvertRow(YuvImage image, float[] lumaLut, ChromaFactors f, float[] cbRow,
		float[] crRow, int y, byte[] rgb)
	{
		var width = image.Width;
		var last = image.ChromaWidth - 1;
		for ( var x = 0; x < width; x++ )
		{
			var i0 = x >> 1;
			var i1 = ( x & 1 ) == 0 ? i0 : Math.Min(i0 + 1, last);
			var cb = 0.5f * ( cbRow[i0] + cbRow[i1] );
			var cr = 0.5f * ( crRow[i0] + crRow[i1] );
			var luma = lumaLut[image.Y[( y * width ) + x]];
			var o = ( ( y * width ) + x ) * 3;
			rgb[o] = ToByte(luma + ( f.CrToR * cr ));
			rgb[o + 1] = ToByte(luma - ( f.CbToG * cb ) - ( f.CrToG * cr ));
			rgb[o + 2] = ToByte(luma + ( f.CbToB * cb ));
		}
	}

	/// <summary>Sample value to 0..255 (luma) or -127.5..127.5 (chroma, centred)</summary>
	private static float[] BuildLut(int bitDepth, bool fullRange, bool chroma)
	{
		var lut = new float[1 << bitDepth];
		var shift = bitDepth - 8;
		for ( var v = 0; v < lut.Length; v++ )
		{
			double value;
			if ( chroma )
			{
				value = fullRange
					? ( v - ( 128 << shift ) ) * 255.0 / ( ( 1 << bitDepth ) - 1 )
					: ( v - ( 128 << shift ) ) * 255.0 / ( 224 << shift );
			}
			else
			{
				value = fullRange
					? v * 255.0 / ( ( 1 << bitDepth ) - 1 )
					: ( v - ( 16 << shift ) ) * 255.0 / ( 219 << shift );
			}

			lut[v] = ( float ) value;
		}

		return lut;
	}

	private static byte ToByte(float value)
	{
		return ( byte ) Math.Clamp(( int ) ( value + 0.5f ), 0, 255);
	}
}

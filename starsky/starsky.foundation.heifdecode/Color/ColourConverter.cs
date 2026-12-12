using System;
using System.Threading.Tasks;

namespace starsky.foundation.heifdecode.Color;

/// <summary>YCbCr to 8-bit RGB (H.273 matrix coefficients), 4:2:0 chroma upsampled bilinearly</summary>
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
		var width = image.Width;
		var height = image.Height;
		var rgb = new byte[checked(width * height * 3)];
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

		var (kr, kb) = Coefficients(colour.MatrixCoefficients, height);
		var kg = 1 - kr - kb;
		var crToR = 2 * ( 1 - kr );
		var cbToB = 2 * ( 1 - kb );
		var crToG = crToR * kr / kg;
		var cbToG = cbToB * kb / kg;
		var chromaLut = BuildLut(image.BitDepthChroma, colour.FullRange, true);
		var cw = image.ChromaWidth;
		var ch = image.ChromaHeight;
		const int rowsPerBlock = 32;
		Parallel.For(0, ( height + rowsPerBlock - 1 ) / rowsPerBlock, block =>
		{
			var cbRow = new float[cw];
			var crRow = new float[cw];
			for ( var y = block * rowsPerBlock; y < Math.Min(height, ( block + 1 ) * rowsPerBlock); y++ )
			{
				// chroma rows sit half a luma row below the row they are listed with
				var near = y >> 1;
				var far = Math.Clamp(( y & 1 ) == 0 ? near - 1 : near + 1, 0, ch - 1);
				for ( var i = 0; i < cw; i++ )
				{
					cbRow[i] = ( 0.75f * chromaLut[image.Cb![( near * cw ) + i]] ) +
					           ( 0.25f * chromaLut[image.Cb![( far * cw ) + i]] );
					crRow[i] = ( 0.75f * chromaLut[image.Cr![( near * cw ) + i]] ) +
					           ( 0.25f * chromaLut[image.Cr![( far * cw ) + i]] );
				}

				for ( var x = 0; x < width; x++ )
				{
					var i0 = x >> 1;
					float cb;
					float cr;
					if ( ( x & 1 ) == 0 )
					{
						cb = cbRow[i0];
						cr = crRow[i0];
					}
					else
					{
						var i1 = Math.Min(i0 + 1, cw - 1);
						cb = 0.5f * ( cbRow[i0] + cbRow[i1] );
						cr = 0.5f * ( crRow[i0] + crRow[i1] );
					}

					var luma = lumaLut[image.Y[( y * width ) + x]];
					var o = ( ( y * width ) + x ) * 3;
					rgb[o] = ToByte(luma + ( ( float ) crToR * cr ));
					rgb[o + 1] = ToByte(luma - ( ( float ) cbToG * cb ) - ( ( float ) crToG * cr ));
					rgb[o + 2] = ToByte(luma + ( ( float ) cbToB * cb ));
				}
			}
		});

		return rgb;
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

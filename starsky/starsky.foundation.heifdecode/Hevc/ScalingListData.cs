namespace starsky.foundation.heifdecode.Hevc;

/// <summary>
///     scaling_list_data() of H.265 7.3.4. Lists are in up-right diagonal scan order as coded,
///     not yet expanded to a matrix: 16 values for 4x4, 64 for the larger sizes.
/// </summary>
internal sealed class ScalingListData
{
	// Table 7-6, intra (matrixId 0-2) and inter (3-5) defaults for 8x8 and up
	private static readonly byte[] DefaultIntra =
	[
		16, 16, 16, 16, 16, 16, 16, 16, 16, 16, 17, 16, 17, 16, 17, 18, 17, 18, 18, 17, 18, 21, 19,
		20, 21, 20, 19, 21, 24, 22, 22, 24, 24, 22, 22, 24, 25, 25, 27, 30, 27, 25, 25, 29, 31, 35,
		35, 31, 29, 36, 41, 44, 41, 36, 47, 54, 54, 47, 65, 70, 65, 88, 88, 115
	];

	private static readonly byte[] DefaultInter =
	[
		16, 16, 16, 16, 16, 16, 16, 16, 16, 16, 17, 17, 17, 17, 17, 18, 18, 18, 18, 18, 18, 20, 20,
		20, 20, 20, 20, 20, 24, 24, 24, 24, 24, 24, 24, 24, 25, 25, 25, 25, 25, 25, 25, 28, 28, 28,
		28, 28, 28, 33, 33, 33, 33, 33, 41, 41, 41, 41, 54, 54, 54, 71, 71, 91
	];

	/// <summary>[sizeId 0..3][matrixId 0..5]; 32x32 only has matrixId 0 and 3 coded, the rest is null</summary>
	public byte[][][] Lists { get; } = new byte[4][][];

	/// <summary>DC value of the 16x16 and 32x32 lists: [sizeId - 2][matrixId]</summary>
	public int[][] Dc { get; } = [new int[6], new int[6]];

	private ScalingListData()
	{
		for ( var sizeId = 0; sizeId < 4; sizeId++ )
		{
			Lists[sizeId] = new byte[6][];
		}
	}

	private static int Step(int sizeId) => sizeId == 3 ? 3 : 1;

	private static byte[] DefaultList(int sizeId, int matrixId)
	{
		if ( sizeId == 0 )
		{
			var flat = new byte[16];
			System.Array.Fill(flat, ( byte ) 16);
			return flat;
		}

		return ( byte[] ) ( matrixId < 3 ? DefaultIntra : DefaultInter ).Clone();
	}

	/// <summary>Used when scaling_list_enabled_flag is set but no list is sent</summary>
	public static ScalingListData CreateDefault()
	{
		var data = new ScalingListData();
		for ( var sizeId = 0; sizeId < 4; sizeId++ )
		{
			for ( var matrixId = 0; matrixId < 6; matrixId += Step(sizeId) )
			{
				data.SetDefault(sizeId, matrixId);
			}
		}

		return data;
	}

	private void SetDefault(int sizeId, int matrixId)
	{
		Lists[sizeId][matrixId] = DefaultList(sizeId, matrixId);
		if ( sizeId > 1 )
		{
			Dc[sizeId - 2][matrixId] = 16;
		}
	}

	public static ScalingListData Parse(BitReader r)
	{
		var data = new ScalingListData();
		for ( var sizeId = 0; sizeId < 4; sizeId++ )
		{
			for ( var matrixId = 0; matrixId < 6; matrixId += Step(sizeId) )
			{
				if ( r.ReadFlag() )
				{
					data.ParseExplicit(r, sizeId, matrixId);
				}
				else
				{
					data.ParsePredicted(r, sizeId, matrixId);
				}
			}
		}

		return data;
	}

	/// <summary>Delta 0 = defaults, otherwise a copy of an earlier matrix</summary>
	private void ParsePredicted(BitReader r, int sizeId, int matrixId)
	{
		var delta = r.ReadUe(matrixId / Step(sizeId), "scaling_list_pred_matrix_id_delta");
		if ( delta == 0 )
		{
			SetDefault(sizeId, matrixId);
			return;
		}

		var reference = matrixId - ( delta * Step(sizeId) );
		Lists[sizeId][matrixId] = ( byte[] ) Lists[sizeId][reference].Clone();
		if ( sizeId > 1 )
		{
			Dc[sizeId - 2][matrixId] = Dc[sizeId - 2][reference];
		}
	}

	private void ParseExplicit(BitReader r, int sizeId, int matrixId)
	{
		var next = 8;
		var count = System.Math.Min(64, 1 << ( 4 + ( sizeId << 1 ) ));
		if ( sizeId > 1 )
		{
			next = r.ReadSe(-7, 247, "scaling_list_dc_coef_minus8") + 8;
			Dc[sizeId - 2][matrixId] = next;
		}

		var list = new byte[count];
		for ( var i = 0; i < count; i++ )
		{
			var deltaCoef = r.ReadSe(-128, 127, "scaling_list_delta_coef");
			next = ( next + deltaCoef + 256 ) % 256;
			list[i] = ( byte ) next;
		}

		Lists[sizeId][matrixId] = list;
	}
}

using Microsoft.VisualStudio.TestTools.UnitTesting;
using starsky.foundation.heifdecode.Hevc;

namespace starskytest.starsky.foundation.heifdecode;

[TestClass]
public sealed class VuiTest
{
	[TestMethod]
	public void Vui_HrdWithoutSubPictureParameters_IsSkipped()
	{
		var w = new BitWriter();
		w.Flag(false).Flag(false).Flag(false).Flag(false); // aspect, overscan, video signal, chroma loc
		w.Bits(0, 3).Flag(false); // 3 flags, default display window
		w.Flag(true).Bits(0, 32).Bits(0, 32).Flag(false); // timing, poc_proportional_to_timing
		w.Flag(true); // hrd present
		w.Flag(true).Flag(false); // nal hrd only
		w.Flag(false); // sub_pic_hrd_params_present_flag
		w.Bits(0, 8).Bits(0, 15);
		w.Flag(true).Ue(0); // fixed rate, elemental duration
		w.Ue(0); // cpb_cnt_minus1
		w.Ue(1).Ue(1).Flag(false); // bit rate, cpb size, cbr
		w.Flag(true); // bitstream_restriction_flag
		w.Bits(0, 3).Ue(0).Ue(0).Ue(0).Ue(0).Ue(0);
		var reader = new BitReader(w.Trailing().ToArray());
		var vui = Vui.Parse(reader, 0);
		Assert.IsFalse(vui.ColourDescriptionPresent);
	}
}

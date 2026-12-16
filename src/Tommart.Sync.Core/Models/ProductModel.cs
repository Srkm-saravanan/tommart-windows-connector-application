namespace Tommart_windows.Models
{
    public class ProductModel
    {
        public int ProGId { get; set; }
        public int ProId { get; set; }
        public int ProCodeInt { get; set; }

        public string ProCodeStr { get; set; } = "";
        public string ProName { get; set; } = "";
        public string ProLName { get; set; } = "";
        public string ProPrnName { get; set; } = "";
        public string ProSName { get; set; } = "";
        public string ProHSN { get; set; } = "";

        public int ProStGrpId { get; set; }
        public int ProGrpId { get; set; }
        public int ProDeptId { get; set; }
        public int ProTaxGrpId { get; set; }
        public int ProFloorId { get; set; }
        public int ProSupId { get; set; }
        public int ProSecId { get; set; }
        public int ProUnitId { get; set; }

        public string ProUnit { get; set; } = "";

        public decimal ProUnitPer { get; set; }

        public bool ProAllowMeter { get; set; }
        public bool ProAllowBrand { get; set; }
        public bool ProAllowPattern { get; set; }
        public bool ProAllowStyle { get; set; }
        public bool ProAllowSize { get; set; }
        public bool ProAllowColor { get; set; }
        public bool ProAllowFromToSize { get; set; }

        public bool ProActive { get; set; }

        public int ProQtyDecimal { get; set; }

        public decimal ProMinStock { get; set; }
        public decimal ProTax { get; set; }
        public decimal ProMRP { get; set; }
        public decimal ProPurRate { get; set; }
        public decimal ProWRate { get; set; }
        public decimal ProSRate { get; set; }
        public decimal ProCuRate { get; set; }

        public decimal ProWDiscPer { get; set; }
        public decimal ProSDiscPer { get; set; }
        public decimal ProCuDiscPer { get; set; }

        public decimal ProSLess { get; set; }

        public bool ProIsParentStGrp { get; set; }

        public decimal ProCGSTPer { get; set; }
        public decimal ProSGSTPer { get; set; }
        public decimal ProIGSTPer { get; set; }

        public string ProBarcode { get; set; } = "";

        public decimal ProCases { get; set; }
        public decimal ProACost { get; set; }
        public decimal ProWebRate { get; set; }

        public bool ProWeighScale { get; set; }

        public string ProIngrediants { get; set; } = "";

        public bool ProActiveStock { get; set; }

        public bool ProAllowDisc { get; set; }
        public bool ProIsPack { get; set; }

        public decimal ProCess { get; set; }
        public decimal ProSize { get; set; }
        public decimal ProBoxQty { get; set; }

        public bool ProIsToken { get; set; }
        public bool ProIsCalcGiftVoucher { get; set; }

        public string ProDesignNo { get; set; } = "";
    }
}

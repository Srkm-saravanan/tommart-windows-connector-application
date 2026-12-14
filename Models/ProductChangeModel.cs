namespace Tommart_windows.Models
{
    public class ProductChangeModel
    {
        public int ProId { get; set; }

        public ProductModel? Product { get; set; }

        public string Hash { get; set; } = "";

        public bool IsNew { get; set; }

        public bool IsChanged { get; set; }

        public bool IsDeleted { get; set; }
    }
}
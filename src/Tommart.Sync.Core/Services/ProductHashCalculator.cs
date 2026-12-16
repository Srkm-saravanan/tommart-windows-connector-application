using System.Globalization;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using Tommart_windows.Models;

namespace Tommart.Sync.Core.Services
{
    public static class ProductHashCalculator
    {
        private static readonly PropertyInfo[] SortedProperties = typeof(ProductModel)
            .GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .OrderBy(p => p.Name, StringComparer.Ordinal)
            .ToArray();

        private static readonly string[] SharedCatalogPropertyNames =
        [
            nameof(ProductModel.ProName),
            nameof(ProductModel.ProLName),
            nameof(ProductModel.ProSName),
            nameof(ProductModel.ProPrnName),
            nameof(ProductModel.ProUnit),
            nameof(ProductModel.ProSRate),
            nameof(ProductModel.ProMRP),
            nameof(ProductModel.ProWebRate),
            nameof(ProductModel.ProBarcode),
            nameof(ProductModel.ProActive),
            nameof(ProductModel.ProIngrediants)
        ];

        private static readonly PropertyInfo[] SortedSharedProperties = SortedProperties
            .Where(p => SharedCatalogPropertyNames.Contains(p.Name, StringComparer.Ordinal))
            .ToArray();

        /// <summary>
        /// Losslessly strips trailing fractional zeros from a System.Decimal using its exact
        /// 96-bit mantissa and scale flags without performing any rounding.
        /// </summary>
        public static decimal NormalizeDecimal(decimal value)
        {
            if (value == 0m)
            {
                return 0m;
            }

            Span<int> bits = stackalloc int[4];
            decimal.GetBits(value, bits);

            uint lo = (uint)bits[0];
            uint mid = (uint)bits[1];
            uint hi = (uint)bits[2];
            int flags = bits[3];
            bool isNegative = (flags & unchecked((int)0x80000000)) != 0;
            byte scale = (byte)((flags >> 16) & 0x7F);

            while (scale > 0)
            {
                // Divide 96-bit unsigned integer (hi, mid, lo) by 10
                ulong rem = hi % 10UL;
                uint qHi = (uint)(hi / 10UL);

                ulong midDividend = (rem << 32) | mid;
                rem = midDividend % 10UL;
                uint qMid = (uint)(midDividend / 10UL);

                ulong loDividend = (rem << 32) | lo;
                rem = loDividend % 10UL;
                uint qLo = (uint)(loDividend / 10UL);

                if (rem != 0)
                {
                    break;
                }

                hi = qHi;
                mid = qMid;
                lo = qLo;
                scale--;
            }

            return new decimal((int)lo, (int)mid, (int)hi, isNegative, scale);
        }

        public static string CalculateSqlMasterHash(ProductModel product)
        {
            ArgumentNullException.ThrowIfNull(product);
            return ComputeHashForProperties(product, SortedProperties);
        }

        public static string CalculateSharedCatalogHash(ProductModel product)
        {
            ArgumentNullException.ThrowIfNull(product);
            return ComputeHashForProperties(product, SortedSharedProperties);
        }

        public static string CalculatePrivateProductHash(ProductModel product)
        {
            ArgumentNullException.ThrowIfNull(product);
            StringBuilder canonical = new StringBuilder();
            AppendField(canonical, nameof(ProductModel.ProId), product.ProId);
            AppendField(canonical, nameof(ProductModel.ProCodeInt), product.ProCodeInt);
            AppendField(canonical, nameof(ProductModel.ProPurRate), product.ProPurRate);
            AppendField(canonical, nameof(ProductModel.ProACost), product.ProACost);
            AppendField(canonical, nameof(ProductModel.ProSupId), product.ProSupId);
            AppendField(canonical, nameof(ProductModel.ProWRate), product.ProWRate);
            AppendField(canonical, nameof(ProductModel.ProWDiscPer), product.ProWDiscPer);
            byte[] bytes = Encoding.UTF8.GetBytes(canonical.ToString());
            return Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
        }

        /// <summary>
        /// Explicitly distinguishes null ("<null>"), empty (""), and trimmed non-empty strings.
        /// Whitespace-only strings normalize to empty ("") to avoid spurious sync loops across SQL CHAR padding.
        /// </summary>
        public static string CanonicalizeStringForHash(string? value)
        {
            if (value == null)
            {
                return "<null>";
            }

            string trimmed = value.Trim();
            return trimmed.Length == 0 ? "<empty>" : "s:" + trimmed;
        }

        private static string ComputeHashForProperties(ProductModel product, PropertyInfo[] properties)
        {
            StringBuilder canonical = new StringBuilder();
            foreach (PropertyInfo property in properties)
            {
                AppendField(canonical, property.Name, property.GetValue(product));
            }

            byte[] bytes = Encoding.UTF8.GetBytes(canonical.ToString());
            return Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
        }

        private static void AppendField(StringBuilder canonical, string name, object? value)
        {
            string text;
            if (value == null)
            {
                text = "<null>";
            }
            else if (value is string strValue)
            {
                text = CanonicalizeStringForHash(strValue);
            }
            else if (value is decimal decimalValue)
            {
                text = NormalizeDecimal(decimalValue).ToString("G29", CultureInfo.InvariantCulture);
            }
            else if (value is double doubleValue)
            {
                text = double.IsFinite(doubleValue)
                    ? NormalizeDecimal(Convert.ToDecimal(doubleValue, CultureInfo.InvariantCulture))
                        .ToString("G29", CultureInfo.InvariantCulture)
                    : "<nonfinite>";
            }
            else if (value is float floatValue)
            {
                text = float.IsFinite(floatValue)
                    ? NormalizeDecimal(Convert.ToDecimal(floatValue, CultureInfo.InvariantCulture))
                        .ToString("G29", CultureInfo.InvariantCulture)
                    : "<nonfinite>";
            }
            else if (value is bool boolValue)
            {
                text = boolValue ? "true" : "false";
            }
            else if (value is IFormattable formattable)
            {
                text = formattable.ToString(null, CultureInfo.InvariantCulture) ?? "<null>";
            }
            else
            {
                text = value.ToString() ?? "<null>";
            }

            canonical.Append(name.Length);
            canonical.Append(':');
            canonical.Append(name);
            canonical.Append('=');
            canonical.Append(text.Length);
            canonical.Append(':');
            canonical.Append(text);
            canonical.Append('|');
        }
    }
}

using Microsoft.Data.SqlClient;
using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Tommart.Sync.Core.Models;
using Tommart.Sync.Core.Services;
using Tommart_windows.Models;

namespace Tommart_windows.Data
{
    public class DatabaseService : ISqlProductRepository
    {
        // =====================================================
        // DATABASE CONNECTION
        // =====================================================

        private readonly string _connectionString =
    "Server=OBITOPC\\SQLEXPRESS;" +
    "Database=THOMAS_TRADERS;" +
    "User Id=sa;" +
    "Password=123;" +
    "TrustServerCertificate=True;";


        public string GetTargetDatabaseName()
        {
            var builder = new SqlConnectionStringBuilder(_connectionString);
            return builder.InitialCatalog ?? "";
        }

        // =====================================================
        // TEST CONNECTION
        // =====================================================

        public bool TestConnection(
            out string message)
        {
            try
            {
                using SqlConnection connection =
                    new SqlConnection(
                        _connectionString);

                connection.Open();

                message =
                    "SQL Server connection successful!\n\n" +
                    $"Database: {GetTargetDatabaseName()}\n" +
                    "Status: Connected";

                return true;
            }
            catch (SqlException ex)
            {
                message =
                    "SQL Server connection failed.\n\n" +
                    "Error Number: " +
                    ex.Number +
                    "\n\n" +
                    LogSanitizer.Sanitize(ex.Message);

                return false;
            }
            catch (Exception ex)
            {
                message =
                    "Unexpected database error.\n\n" +
                    LogSanitizer.Sanitize(ex.Message);

                return false;
            }
        }


        // =====================================================
        // GET PRODUCT COUNT
        // =====================================================

        public int GetProductCount()
        {
            const string sql = @"
                SELECT COUNT(*)
                FROM dbo.Product;
            ";

            using SqlConnection connection =
                new SqlConnection(
                    _connectionString);

            using SqlCommand command =
                new SqlCommand(
                    sql,
                    connection);

            connection.Open();

            object? result =
                command.ExecuteScalar();

            return Convert.ToInt32(
                result);
        }


        // =====================================================
        // GET ALL PRODUCTS
        // =====================================================

        public List<ProductModel> GetProducts()
        {
            return GetProductsForSynchronization();
        }


        // =====================================================
        // GET PRODUCTS FOR SYNCHRONIZATION
        // =====================================================

        public List<ProductModel>
            GetProductsForSynchronization()
        {
            const string sql = @"
                SELECT
                    ProGId,
                    ProId,
                    ProCodeInt,
                    ProCodeStr,
                    ProName,
                    ProLName,
                    ProPrnName,
                    ProSName,
                    ProHSN,

                    ProStGrpId,
                    ProGrpId,
                    ProDeptId,
                    ProTaxGrpId,
                    ProFloorId,
                    ProSupId,
                    ProSecId,
                    ProUnitId,

                    ProUnit,
                    ProUnitPer,

                    ProAllowMeter,
                    ProAllowBrand,
                    ProAllowPattern,
                    ProAllowStyle,
                    ProAllowSize,
                    ProAllowColor,
                    ProAllowFromToSize,

                    ProActive,
                    ProQtyDecimal,

                    ProMinStock,
                    ProTax,
                    ProMRP,
                    ProPurRate,
                    ProWRate,
                    ProSRate,
                    ProCuRate,

                    ProWDiscPer,
                    ProSDiscPer,
                    ProCuDiscPer,

                    ProSLess,

                    ProIsParentStGrp,

                    ProCGSTPer,
                    ProSGSTPer,
                    ProIGSTPer,

                    ProBarcode,

                    ProCases,
                    ProACost,
                    ProWebRate,

                    ProWeighScale,

                    ProIngrediants,

                    ProActiveStock,

                    ProAllowDisc,
                    ProIsPack,

                    ProCess,
                    ProSize,
                    ProBoxQty,

                    ProIsToken,
                    ProIsCalcGiftVoucher,

                    ProDesignNo

                FROM dbo.Product

                ORDER BY ProId;
            ";

            List<ProductModel> products =
                new List<ProductModel>();

            using SqlConnection connection =
                new SqlConnection(
                    _connectionString);

            using SqlCommand command =
                new SqlCommand(
                    sql,
                    connection);

            connection.Open();

            using SqlDataReader reader =
                command.ExecuteReader();

            while (reader.Read())
            {
                ProductModel product =
                    new ProductModel
                    {
                        // -----------------------------------------
                        // IDENTIFICATION
                        // -----------------------------------------

                        ProGId =
                            GetInt(
                                reader,
                                "ProGId"),

                        ProId =
                            GetInt(
                                reader,
                                "ProId"),

                        ProCodeInt =
                            GetInt(
                                reader,
                                "ProCodeInt"),


                        // -----------------------------------------
                        // NAMES
                        // -----------------------------------------

                        ProCodeStr =
                            GetString(
                                reader,
                                "ProCodeStr"),

                        ProName =
                            GetString(
                                reader,
                                "ProName"),

                        ProLName =
                            GetString(
                                reader,
                                "ProLName"),

                        ProPrnName =
                            GetString(
                                reader,
                                "ProPrnName"),

                        ProSName =
                            GetString(
                                reader,
                                "ProSName"),

                        ProHSN =
                            GetString(
                                reader,
                                "ProHSN"),


                        // -----------------------------------------
                        // GROUPS
                        // -----------------------------------------

                        ProStGrpId =
                            GetInt(
                                reader,
                                "ProStGrpId"),

                        ProGrpId =
                            GetInt(
                                reader,
                                "ProGrpId"),

                        ProDeptId =
                            GetInt(
                                reader,
                                "ProDeptId"),

                        ProTaxGrpId =
                            GetInt(
                                reader,
                                "ProTaxGrpId"),

                        ProFloorId =
                            GetInt(
                                reader,
                                "ProFloorId"),

                        ProSupId =
                            GetInt(
                                reader,
                                "ProSupId"),

                        ProSecId =
                            GetInt(
                                reader,
                                "ProSecId"),

                        ProUnitId =
                            GetInt(
                                reader,
                                "ProUnitId"),


                        // -----------------------------------------
                        // UNIT
                        // -----------------------------------------

                        ProUnit =
                            GetString(
                                reader,
                                "ProUnit"),

                        ProUnitPer =
                            GetDecimal(
                                reader,
                                "ProUnitPer"),


                        // -----------------------------------------
                        // PRODUCT OPTIONS
                        // -----------------------------------------

                        ProAllowMeter =
                            GetBool(
                                reader,
                                "ProAllowMeter"),

                        ProAllowBrand =
                            GetBool(
                                reader,
                                "ProAllowBrand"),

                        ProAllowPattern =
                            GetBool(
                                reader,
                                "ProAllowPattern"),

                        ProAllowStyle =
                            GetBool(
                                reader,
                                "ProAllowStyle"),

                        ProAllowSize =
                            GetBool(
                                reader,
                                "ProAllowSize"),

                        ProAllowColor =
                            GetBool(
                                reader,
                                "ProAllowColor"),

                        ProAllowFromToSize =
                            GetBool(
                                reader,
                                "ProAllowFromToSize"),


                        // -----------------------------------------
                        // STATUS
                        // -----------------------------------------

                        ProActive =
                            GetBool(
                                reader,
                                "ProActive"),

                        ProQtyDecimal =
                            GetInt(
                                reader,
                                "ProQtyDecimal"),


                        // -----------------------------------------
                        // STOCK / TAX / PRICES
                        // -----------------------------------------

                        ProMinStock =
                            GetDecimal(
                                reader,
                                "ProMinStock"),

                        ProTax =
                            GetDecimal(
                                reader,
                                "ProTax"),

                        ProMRP =
                            GetDecimal(
                                reader,
                                "ProMRP"),

                        ProPurRate =
                            GetDecimal(
                                reader,
                                "ProPurRate"),

                        ProWRate =
                            GetDecimal(
                                reader,
                                "ProWRate"),

                        ProSRate =
                            GetDecimal(
                                reader,
                                "ProSRate"),

                        ProCuRate =
                            GetDecimal(
                                reader,
                                "ProCuRate"),


                        // -----------------------------------------
                        // DISCOUNTS
                        // -----------------------------------------

                        ProWDiscPer =
                            GetDecimal(
                                reader,
                                "ProWDiscPer"),

                        ProSDiscPer =
                            GetDecimal(
                                reader,
                                "ProSDiscPer"),

                        ProCuDiscPer =
                            GetDecimal(
                                reader,
                                "ProCuDiscPer"),


                        // -----------------------------------------
                        // LESS
                        // -----------------------------------------

                        ProSLess =
                            GetDecimal(
                                reader,
                                "ProSLess"),


                        // -----------------------------------------
                        // PARENT STOCK GROUP
                        // -----------------------------------------

                        ProIsParentStGrp =
                            GetBool(
                                reader,
                                "ProIsParentStGrp"),


                        // -----------------------------------------
                        // GST
                        // -----------------------------------------

                        ProCGSTPer =
                            GetDecimal(
                                reader,
                                "ProCGSTPer"),

                        ProSGSTPer =
                            GetDecimal(
                                reader,
                                "ProSGSTPer"),

                        ProIGSTPer =
                            GetDecimal(
                                reader,
                                "ProIGSTPer"),


                        // -----------------------------------------
                        // BARCODE
                        // -----------------------------------------

                        ProBarcode =
                            GetString(
                                reader,
                                "ProBarcode"),


                        // -----------------------------------------
                        // OTHER PRODUCT DATA
                        // -----------------------------------------

                        ProCases =
                            GetDecimal(
                                reader,
                                "ProCases"),

                        ProACost =
                            GetDecimal(
                                reader,
                                "ProACost"),

                        ProWebRate =
                            GetDecimal(
                                reader,
                                "ProWebRate"),

                        ProWeighScale =
                            GetBool(
                                reader,
                                "ProWeighScale"),

                        ProIngrediants =
                            GetString(
                                reader,
                                "ProIngrediants"),

                        ProActiveStock =
                            GetBool(
                                reader,
                                "ProActiveStock"),

                        ProAllowDisc =
                            GetBool(
                                reader,
                                "ProAllowDisc"),

                        ProIsPack =
                            GetBool(
                                reader,
                                "ProIsPack"),

                        ProCess =
                            GetDecimal(
                                reader,
                                "ProCess"),

                        ProSize =
                            GetDecimal(
                                reader,
                                "ProSize"),

                        ProBoxQty =
                            GetDecimal(
                                reader,
                                "ProBoxQty"),

                        ProIsToken =
                            GetBool(
                                reader,
                                "ProIsToken"),

                        ProIsCalcGiftVoucher =
                            GetBool(
                                reader,
                                "ProIsCalcGiftVoucher"),

                        ProDesignNo =
                            GetString(
                                reader,
                                "ProDesignNo")
                    };

                products.Add(product);
            }

            return products;
        }


        // =====================================================
        // SAFE REPOSITORY & TARGETED READ/UPDATE (PHASE 8C.1)
        // =====================================================
        // Automated DELETE FROM dbo.Product and unsafe 58-column
        // INSERT/UPDATE methods are removed in Phase 8C.1.
        // =====================================================

        public async Task<SqlCatalogSnapshot> GetCatalogSnapshotAsync(
            CancellationToken cancellationToken)
        {
            return await Task.Run(
                () => ReadVerifiedSnapshot(cancellationToken),
                cancellationToken).ConfigureAwait(false);
        }

        private SqlCatalogSnapshot ReadVerifiedSnapshot(CancellationToken cancellationToken)
        {
            const string countSql = "SELECT COUNT(*) FROM dbo.Product;";
            const string dataSql = @"
                SELECT
                    ProGId, ProId, ProCodeInt, ProCodeStr, ProName, ProLName, ProPrnName, ProSName, ProHSN,
                    ProStGrpId, ProGrpId, ProDeptId, ProTaxGrpId, ProFloorId, ProSupId, ProSecId, ProUnitId,
                    ProUnit, ProUnitPer, ProAllowMeter, ProAllowBrand, ProAllowPattern, ProAllowStyle,
                    ProAllowSize, ProAllowColor, ProAllowFromToSize, ProActive, ProQtyDecimal,
                    ProMinStock, ProTax, ProMRP, ProPurRate, ProWRate, ProSRate, ProCuRate,
                    ProWDiscPer, ProSDiscPer, ProCuDiscPer, ProSLess, ProIsParentStGrp,
                    ProCGSTPer, ProSGSTPer, ProIGSTPer, ProBarcode, ProCases, ProACost, ProWebRate,
                    ProWeighScale, ProIngrediants, ProActiveStock, ProAllowDisc, ProIsPack,
                    ProCess, ProSize, ProBoxQty, ProIsToken, ProIsCalcGiftVoucher, ProDesignNo
                FROM dbo.Product
                ORDER BY ProId;
            ";

            var products = new List<ProductModel>();
            int expectedCount = 0;

            try
            {
                using var connection = new SqlConnection(_connectionString);
                connection.Open();

                using var transaction = connection.BeginTransaction(IsolationLevel.RepeatableRead);

                using (var countCmd = new SqlCommand(countSql, connection, transaction))
                {
                    expectedCount = Convert.ToInt32(countCmd.ExecuteScalar());
                }

                using (var dataCmd = new SqlCommand(dataSql, connection, transaction))
                using (SqlDataReader reader = dataCmd.ExecuteReader())
                {
                    while (reader.Read())
                    {
                        if (cancellationToken.IsCancellationRequested)
                        {
                            return new SqlCatalogSnapshot
                            {
                                Products = products,
                                IsComplete = false,
                                WasTruncated = true,
                                ExpectedRowCount = expectedCount,
                                IncompleteReason = "SQL snapshot read was cancelled before reaching EOF."
                            };
                        }

                        products.Add(MapReaderToProduct(reader));
                    }
                }

                transaction.Commit();

                if (products.Count != expectedCount)
                {
                    return new SqlCatalogSnapshot
                    {
                        Products = products,
                        IsComplete = false,
                        WasTruncated = true,
                        ExpectedRowCount = expectedCount,
                        IncompleteReason = $"SQL snapshot row count mismatch (expected {expectedCount}, read {products.Count})."
                    };
                }

                return new SqlCatalogSnapshot
                {
                    Products = products,
                    IsComplete = true,
                    WasTruncated = false,
                    ExpectedRowCount = expectedCount
                };
            }
            catch (Exception ex)
            {
                return new SqlCatalogSnapshot
                {
                    Products = products,
                    IsComplete = false,
                    WasTruncated = true,
                    ExpectedRowCount = expectedCount > 0 ? expectedCount : null,
                    IncompleteReason = "SQL snapshot failed: " + LogSanitizer.Sanitize(ex.Message)
                };
            }
        }

        private static ProductModel MapReaderToProduct(SqlDataReader reader) =>
            new ProductModel
            {
                ProGId = GetInt(reader, "ProGId"),
                ProId = GetInt(reader, "ProId"),
                ProCodeInt = GetInt(reader, "ProCodeInt"),
                ProCodeStr = GetString(reader, "ProCodeStr"),
                ProName = GetString(reader, "ProName"),
                ProLName = GetString(reader, "ProLName"),
                ProPrnName = GetString(reader, "ProPrnName"),
                ProSName = GetString(reader, "ProSName"),
                ProHSN = GetString(reader, "ProHSN"),
                ProStGrpId = GetInt(reader, "ProStGrpId"),
                ProGrpId = GetInt(reader, "ProGrpId"),
                ProDeptId = GetInt(reader, "ProDeptId"),
                ProTaxGrpId = GetInt(reader, "ProTaxGrpId"),
                ProFloorId = GetInt(reader, "ProFloorId"),
                ProSupId = GetInt(reader, "ProSupId"),
                ProSecId = GetInt(reader, "ProSecId"),
                ProUnitId = GetInt(reader, "ProUnitId"),
                ProUnit = GetString(reader, "ProUnit"),
                ProUnitPer = GetDecimal(reader, "ProUnitPer"),
                ProAllowMeter = GetBool(reader, "ProAllowMeter"),
                ProAllowBrand = GetBool(reader, "ProAllowBrand"),
                ProAllowPattern = GetBool(reader, "ProAllowPattern"),
                ProAllowStyle = GetBool(reader, "ProAllowStyle"),
                ProAllowSize = GetBool(reader, "ProAllowSize"),
                ProAllowColor = GetBool(reader, "ProAllowColor"),
                ProAllowFromToSize = GetBool(reader, "ProAllowFromToSize"),
                ProActive = GetBool(reader, "ProActive"),
                ProQtyDecimal = GetInt(reader, "ProQtyDecimal"),
                ProMinStock = GetDecimal(reader, "ProMinStock"),
                ProTax = GetDecimal(reader, "ProTax"),
                ProMRP = GetDecimal(reader, "ProMRP"),
                ProPurRate = GetDecimal(reader, "ProPurRate"),
                ProWRate = GetDecimal(reader, "ProWRate"),
                ProSRate = GetDecimal(reader, "ProSRate"),
                ProCuRate = GetDecimal(reader, "ProCuRate"),
                ProWDiscPer = GetDecimal(reader, "ProWDiscPer"),
                ProSDiscPer = GetDecimal(reader, "ProSDiscPer"),
                ProCuDiscPer = GetDecimal(reader, "ProCuDiscPer"),
                ProSLess = GetDecimal(reader, "ProSLess"),
                ProIsParentStGrp = GetBool(reader, "ProIsParentStGrp"),
                ProCGSTPer = GetDecimal(reader, "ProCGSTPer"),
                ProSGSTPer = GetDecimal(reader, "ProSGSTPer"),
                ProIGSTPer = GetDecimal(reader, "ProIGSTPer"),
                ProBarcode = GetString(reader, "ProBarcode"),
                ProCases = GetDecimal(reader, "ProCases"),
                ProACost = GetDecimal(reader, "ProACost"),
                ProWebRate = GetDecimal(reader, "ProWebRate"),
                ProWeighScale = GetBool(reader, "ProWeighScale"),
                ProIngrediants = GetString(reader, "ProIngrediants"),
                ProActiveStock = GetBool(reader, "ProActiveStock"),
                ProAllowDisc = GetBool(reader, "ProAllowDisc"),
                ProIsPack = GetBool(reader, "ProIsPack"),
                ProCess = GetDecimal(reader, "ProCess"),
                ProSize = GetDecimal(reader, "ProSize"),
                ProBoxQty = GetDecimal(reader, "ProBoxQty"),
                ProIsToken = GetBool(reader, "ProIsToken"),
                ProIsCalcGiftVoucher = GetBool(reader, "ProIsCalcGiftVoucher"),
                ProDesignNo = GetString(reader, "ProDesignNo")
            };

        public async Task<int> GetProductCountAsync(
            CancellationToken cancellationToken)
        {
            return await Task.Run(
                GetProductCount,
                cancellationToken).ConfigureAwait(false);
        }

        public async Task<ProductModel?> GetProductByIdAsync(
            int proId,
            CancellationToken cancellationToken)
        {
            return await Task.Run(
                () => GetProductById(proId),
                cancellationToken).ConfigureAwait(false);
        }

        public ProductModel? GetProductById(int proId)
        {
            if (proId <= 0)
            {
                return null;
            }

            const string sql = @"
                SELECT
                    ProGId,
                    ProId,
                    ProCodeInt,
                    ProCodeStr,
                    ProName,
                    ProLName,
                    ProPrnName,
                    ProSName,
                    ProHSN,
                    ProStGrpId,
                    ProGrpId,
                    ProDeptId,
                    ProTaxGrpId,
                    ProFloorId,
                    ProSupId,
                    ProSecId,
                    ProUnitId,
                    ProUnit,
                    ProUnitPer,
                    ProAllowMeter,
                    ProAllowBrand,
                    ProAllowPattern,
                    ProAllowStyle,
                    ProAllowSize,
                    ProAllowColor,
                    ProAllowFromToSize,
                    ProActive,
                    ProQtyDecimal,
                    ProMinStock,
                    ProTax,
                    ProMRP,
                    ProPurRate,
                    ProWRate,
                    ProSRate,
                    ProCuRate,
                    ProWDiscPer,
                    ProSDiscPer,
                    ProCuDiscPer,
                    ProSLess,
                    ProIsParentStGrp,
                    ProCGSTPer,
                    ProSGSTPer,
                    ProIGSTPer,
                    ProBarcode,
                    ProCases,
                    ProACost,
                    ProWebRate,
                    ProWeighScale,
                    ProIngrediants,
                    ProActiveStock,
                    ProAllowDisc,
                    ProIsPack,
                    ProCess,
                    ProSize,
                    ProBoxQty,
                    ProIsToken,
                    ProIsCalcGiftVoucher,
                    ProDesignNo
                FROM dbo.Product
                WHERE ProId = @ProId;
            ";

            using SqlConnection connection = new SqlConnection(_connectionString);
            using SqlCommand command = new SqlCommand(sql, connection);
            command.Parameters.Add("@ProId", SqlDbType.Int).Value = proId;

            connection.Open();
            using SqlDataReader reader = command.ExecuteReader();
            if (!reader.Read())
            {
                return null;
            }

            return new ProductModel
            {
                ProGId = GetInt(reader, "ProGId"),
                ProId = GetInt(reader, "ProId"),
                ProCodeInt = GetInt(reader, "ProCodeInt"),
                ProCodeStr = GetString(reader, "ProCodeStr"),
                ProName = GetString(reader, "ProName"),
                ProLName = GetString(reader, "ProLName"),
                ProPrnName = GetString(reader, "ProPrnName"),
                ProSName = GetString(reader, "ProSName"),
                ProHSN = GetString(reader, "ProHSN"),
                ProStGrpId = GetInt(reader, "ProStGrpId"),
                ProGrpId = GetInt(reader, "ProGrpId"),
                ProDeptId = GetInt(reader, "ProDeptId"),
                ProTaxGrpId = GetInt(reader, "ProTaxGrpId"),
                ProFloorId = GetInt(reader, "ProFloorId"),
                ProSupId = GetInt(reader, "ProSupId"),
                ProSecId = GetInt(reader, "ProSecId"),
                ProUnitId = GetInt(reader, "ProUnitId"),
                ProUnit = GetString(reader, "ProUnit"),
                ProUnitPer = GetDecimal(reader, "ProUnitPer"),
                ProAllowMeter = GetBool(reader, "ProAllowMeter"),
                ProAllowBrand = GetBool(reader, "ProAllowBrand"),
                ProAllowPattern = GetBool(reader, "ProAllowPattern"),
                ProAllowStyle = GetBool(reader, "ProAllowStyle"),
                ProAllowSize = GetBool(reader, "ProAllowSize"),
                ProAllowColor = GetBool(reader, "ProAllowColor"),
                ProAllowFromToSize = GetBool(reader, "ProAllowFromToSize"),
                ProActive = GetBool(reader, "ProActive"),
                ProQtyDecimal = GetInt(reader, "ProQtyDecimal"),
                ProMinStock = GetDecimal(reader, "ProMinStock"),
                ProTax = GetDecimal(reader, "ProTax"),
                ProMRP = GetDecimal(reader, "ProMRP"),
                ProPurRate = GetDecimal(reader, "ProPurRate"),
                ProWRate = GetDecimal(reader, "ProWRate"),
                ProSRate = GetDecimal(reader, "ProSRate"),
                ProCuRate = GetDecimal(reader, "ProCuRate"),
                ProWDiscPer = GetDecimal(reader, "ProWDiscPer"),
                ProSDiscPer = GetDecimal(reader, "ProSDiscPer"),
                ProCuDiscPer = GetDecimal(reader, "ProCuDiscPer"),
                ProSLess = GetDecimal(reader, "ProSLess"),
                ProIsParentStGrp = GetBool(reader, "ProIsParentStGrp"),
                ProCGSTPer = GetDecimal(reader, "ProCGSTPer"),
                ProSGSTPer = GetDecimal(reader, "ProSGSTPer"),
                ProIGSTPer = GetDecimal(reader, "ProIGSTPer"),
                ProBarcode = GetString(reader, "ProBarcode"),
                ProCases = GetDecimal(reader, "ProCases"),
                ProACost = GetDecimal(reader, "ProACost"),
                ProWebRate = GetDecimal(reader, "ProWebRate"),
                ProWeighScale = GetBool(reader, "ProWeighScale"),
                ProIngrediants = GetString(reader, "ProIngrediants"),
                ProActiveStock = GetBool(reader, "ProActiveStock"),
                ProAllowDisc = GetBool(reader, "ProAllowDisc"),
                ProIsPack = GetBool(reader, "ProIsPack"),
                ProCess = GetDecimal(reader, "ProCess"),
                ProSize = GetDecimal(reader, "ProSize"),
                ProBoxQty = GetDecimal(reader, "ProBoxQty"),
                ProIsToken = GetBool(reader, "ProIsToken"),
                ProIsCalcGiftVoucher = GetBool(reader, "ProIsCalcGiftVoucher"),
                ProDesignNo = GetString(reader, "ProDesignNo")
            };
        }

        public async Task<bool> UpdateSharedProductFieldsAsync(
            SharedSqlUpdatePatch patch,
            CancellationToken cancellationToken)
        {
            if (patch == null)
            {
                throw new ArgumentNullException(nameof(patch));
            }

            if (patch.ProId <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(patch), "ProId must be positive.");
            }

            const string sql = @"
                UPDATE dbo.Product
                SET
                    ProName = @ProName,
                    ProLName = @ProLName,
                    ProSName = @ProSName,
                    ProPrnName = @ProPrnName,
                    ProWebRate = @ProWebRate
                WHERE ProId = @ProId;
            ";

            using SqlConnection connection = new SqlConnection(_connectionString);
            using SqlCommand command = new SqlCommand(sql, connection);

            command.Parameters.Add("@ProId", SqlDbType.Int).Value = patch.ProId;
            command.Parameters.Add("@ProName", SqlDbType.NVarChar, 200).Value = patch.ProName ?? "";
            command.Parameters.Add("@ProLName", SqlDbType.NVarChar, 200).Value = patch.ProLName ?? "";
            command.Parameters.Add("@ProSName", SqlDbType.NVarChar, 200).Value = patch.ProSName ?? "";
            command.Parameters.Add("@ProPrnName", SqlDbType.NVarChar, 200).Value = patch.ProPrnName ?? "";

            SqlParameter webRateParam = command.Parameters.Add("@ProWebRate", SqlDbType.Decimal);
            webRateParam.Precision = 18;
            webRateParam.Scale = 2;
            webRateParam.Value = patch.ProWebRate;

            await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
            int rowsAffected = await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            return rowsAffected > 0;
        }

        // =====================================================
        // STRING
        // =====================================================

        private static string GetString(
            SqlDataReader reader,
            string column)
        {
            object value =
                reader[column];

            if (value == DBNull.Value)
            {
                return "";
            }

            return value.ToString() ?? "";
        }


        // =====================================================
        // INTEGER
        // =====================================================

        private static int GetInt(
            SqlDataReader reader,
            string column)
        {
            object value =
                reader[column];

            if (value == DBNull.Value)
            {
                return 0;
            }

            return Convert.ToInt32(
                value);
        }


        // =====================================================
        // DECIMAL
        // =====================================================

        private static decimal GetDecimal(
            SqlDataReader reader,
            string column)
        {
            object value =
                reader[column];

            if (value == DBNull.Value)
            {
                return 0m;
            }

            return Convert.ToDecimal(
                value);
        }


        // =====================================================
        // BOOLEAN
        // =====================================================

        private static bool GetBool(
            SqlDataReader reader,
            string column)
        {
            object value =
                reader[column];

            if (value == DBNull.Value)
            {
                return false;
            }

            return Convert.ToBoolean(
                value);
        }
    }
}
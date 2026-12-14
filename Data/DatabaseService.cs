using Microsoft.Data.SqlClient;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Tommart_windows.Models;

namespace Tommart_windows.Data
{
    public class DatabaseService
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
                    "Server: OBITOPC\\SQLEXPRESS\n" +
                    "Database: THOMAS_TRADERS\n" +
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
                    ex.Message;

                return false;
            }
            catch (Exception ex)
            {
                message =
                    "Unexpected database error.\n\n" +
                    ex.Message;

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
        // UPDATE PRODUCT FROM SYNCHRONIZATION
        // =====================================================
        //
        // This method is intentionally kept separate from the
        // general UpdateProduct method because the bidirectional
        // synchronization engine calls this method explicitly.
        // It uses ProId as the stable product key and updates
        // every ProductModel field in SQL Server.
        // =====================================================

        public bool UpdateProductFromSynchronization(
            ProductModel product)
        {
            if (product == null)
            {
                throw new ArgumentNullException(
                    nameof(product));
            }

            return UpdateProduct(product);
        }


        // =====================================================
        // UPDATE PRODUCT FROM FIRESTORE
        // =====================================================

        public bool UpdateProduct(
            ProductModel product)
        {
            if (product == null)
            {
                throw new ArgumentNullException(
                    nameof(product));
            }


            const string sql = @"
                UPDATE dbo.Product
                SET
                    ProGId = @ProGId,
                    ProCodeInt = @ProCodeInt,
                    ProCodeStr = @ProCodeStr,

                    ProName = @ProName,
                    ProLName = @ProLName,
                    ProPrnName = @ProPrnName,
                    ProSName = @ProSName,
                    ProHSN = @ProHSN,

                    ProStGrpId = @ProStGrpId,
                    ProGrpId = @ProGrpId,
                    ProDeptId = @ProDeptId,
                    ProTaxGrpId = @ProTaxGrpId,
                    ProFloorId = @ProFloorId,
                    ProSupId = @ProSupId,
                    ProSecId = @ProSecId,
                    ProUnitId = @ProUnitId,

                    ProUnit = @ProUnit,
                    ProUnitPer = @ProUnitPer,

                    ProAllowMeter = @ProAllowMeter,
                    ProAllowBrand = @ProAllowBrand,
                    ProAllowPattern = @ProAllowPattern,
                    ProAllowStyle = @ProAllowStyle,
                    ProAllowSize = @ProAllowSize,
                    ProAllowColor = @ProAllowColor,
                    ProAllowFromToSize = @ProAllowFromToSize,

                    ProActive = @ProActive,
                    ProQtyDecimal = @ProQtyDecimal,

                    ProMinStock = @ProMinStock,
                    ProTax = @ProTax,
                    ProMRP = @ProMRP,
                    ProPurRate = @ProPurRate,
                    ProWRate = @ProWRate,
                    ProSRate = @ProSRate,
                    ProCuRate = @ProCuRate,

                    ProWDiscPer = @ProWDiscPer,
                    ProSDiscPer = @ProSDiscPer,
                    ProCuDiscPer = @ProCuDiscPer,

                    ProSLess = @ProSLess,

                    ProIsParentStGrp = @ProIsParentStGrp,

                    ProCGSTPer = @ProCGSTPer,
                    ProSGSTPer = @ProSGSTPer,
                    ProIGSTPer = @ProIGSTPer,

                    ProBarcode = @ProBarcode,

                    ProCases = @ProCases,
                    ProACost = @ProACost,
                    ProWebRate = @ProWebRate,

                    ProWeighScale = @ProWeighScale,

                    ProIngrediants = @ProIngrediants,

                    ProActiveStock = @ProActiveStock,

                    ProAllowDisc = @ProAllowDisc,
                    ProIsPack = @ProIsPack,

                    ProCess = @ProCess,
                    ProSize = @ProSize,
                    ProBoxQty = @ProBoxQty,

                    ProIsToken = @ProIsToken,
                    ProIsCalcGiftVoucher = @ProIsCalcGiftVoucher,

                    ProDesignNo = @ProDesignNo

                WHERE ProId = @ProId;
            ";


            using SqlConnection connection =
                new SqlConnection(
                    _connectionString);

            using SqlCommand command =
                new SqlCommand(
                    sql,
                    connection);


            // =================================================
            // PARAMETERS
            // =================================================

            command.Parameters.AddWithValue(
                "@ProId",
                product.ProId);

            command.Parameters.AddWithValue(
                "@ProGId",
                product.ProGId);

            command.Parameters.AddWithValue(
                "@ProCodeInt",
                product.ProCodeInt);

            command.Parameters.AddWithValue(
                "@ProCodeStr",
                product.ProCodeStr ?? "");

            command.Parameters.AddWithValue(
                "@ProName",
                product.ProName ?? "");

            command.Parameters.AddWithValue(
                "@ProLName",
                product.ProLName ?? "");

            command.Parameters.AddWithValue(
                "@ProPrnName",
                product.ProPrnName ?? "");

            command.Parameters.AddWithValue(
                "@ProSName",
                product.ProSName ?? "");

            command.Parameters.AddWithValue(
                "@ProHSN",
                product.ProHSN ?? "");


            command.Parameters.AddWithValue(
                "@ProStGrpId",
                product.ProStGrpId);

            command.Parameters.AddWithValue(
                "@ProGrpId",
                product.ProGrpId);

            command.Parameters.AddWithValue(
                "@ProDeptId",
                product.ProDeptId);

            command.Parameters.AddWithValue(
                "@ProTaxGrpId",
                product.ProTaxGrpId);

            command.Parameters.AddWithValue(
                "@ProFloorId",
                product.ProFloorId);

            command.Parameters.AddWithValue(
                "@ProSupId",
                product.ProSupId);

            command.Parameters.AddWithValue(
                "@ProSecId",
                product.ProSecId);

            command.Parameters.AddWithValue(
                "@ProUnitId",
                product.ProUnitId);


            command.Parameters.AddWithValue(
                "@ProUnit",
                product.ProUnit ?? "");

            command.Parameters.AddWithValue(
                "@ProUnitPer",
                product.ProUnitPer);


            command.Parameters.AddWithValue(
                "@ProAllowMeter",
                product.ProAllowMeter);

            command.Parameters.AddWithValue(
                "@ProAllowBrand",
                product.ProAllowBrand);

            command.Parameters.AddWithValue(
                "@ProAllowPattern",
                product.ProAllowPattern);

            command.Parameters.AddWithValue(
                "@ProAllowStyle",
                product.ProAllowStyle);

            command.Parameters.AddWithValue(
                "@ProAllowSize",
                product.ProAllowSize);

            command.Parameters.AddWithValue(
                "@ProAllowColor",
                product.ProAllowColor);

            command.Parameters.AddWithValue(
                "@ProAllowFromToSize",
                product.ProAllowFromToSize);


            command.Parameters.AddWithValue(
                "@ProActive",
                product.ProActive);

            command.Parameters.AddWithValue(
                "@ProQtyDecimal",
                product.ProQtyDecimal);


            command.Parameters.AddWithValue(
                "@ProMinStock",
                product.ProMinStock);

            command.Parameters.AddWithValue(
                "@ProTax",
                product.ProTax);

            command.Parameters.AddWithValue(
                "@ProMRP",
                product.ProMRP);

            command.Parameters.AddWithValue(
                "@ProPurRate",
                product.ProPurRate);

            command.Parameters.AddWithValue(
                "@ProWRate",
                product.ProWRate);

            command.Parameters.AddWithValue(
                "@ProSRate",
                product.ProSRate);

            command.Parameters.AddWithValue(
                "@ProCuRate",
                product.ProCuRate);


            command.Parameters.AddWithValue(
                "@ProWDiscPer",
                product.ProWDiscPer);

            command.Parameters.AddWithValue(
                "@ProSDiscPer",
                product.ProSDiscPer);

            command.Parameters.AddWithValue(
                "@ProCuDiscPer",
                product.ProCuDiscPer);


            command.Parameters.AddWithValue(
                "@ProSLess",
                product.ProSLess);


            command.Parameters.AddWithValue(
                "@ProIsParentStGrp",
                product.ProIsParentStGrp);


            command.Parameters.AddWithValue(
                "@ProCGSTPer",
                product.ProCGSTPer);

            command.Parameters.AddWithValue(
                "@ProSGSTPer",
                product.ProSGSTPer);

            command.Parameters.AddWithValue(
                "@ProIGSTPer",
                product.ProIGSTPer);


            command.Parameters.AddWithValue(
                "@ProBarcode",
                product.ProBarcode ?? "");


            command.Parameters.AddWithValue(
                "@ProCases",
                product.ProCases);

            command.Parameters.AddWithValue(
                "@ProACost",
                product.ProACost);

            command.Parameters.AddWithValue(
                "@ProWebRate",
                product.ProWebRate);


            command.Parameters.AddWithValue(
                "@ProWeighScale",
                product.ProWeighScale);


            command.Parameters.AddWithValue(
                "@ProIngrediants",
                product.ProIngrediants ?? "");


            command.Parameters.AddWithValue(
                "@ProActiveStock",
                product.ProActiveStock);


            command.Parameters.AddWithValue(
                "@ProAllowDisc",
                product.ProAllowDisc);

            command.Parameters.AddWithValue(
                "@ProIsPack",
                product.ProIsPack);


            command.Parameters.AddWithValue(
                "@ProCess",
                product.ProCess);

            command.Parameters.AddWithValue(
                "@ProSize",
                product.ProSize);

            command.Parameters.AddWithValue(
                "@ProBoxQty",
                product.ProBoxQty);


            command.Parameters.AddWithValue(
                "@ProIsToken",
                product.ProIsToken);

            command.Parameters.AddWithValue(
                "@ProIsCalcGiftVoucher",
                product.ProIsCalcGiftVoucher);


            command.Parameters.AddWithValue(
                "@ProDesignNo",
                product.ProDesignNo ?? "");


            // =================================================
            // EXECUTE
            // =================================================

            connection.Open();

            int rowsAffected =
                command.ExecuteNonQuery();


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
        // GET PRODUCT BY ID FOR SYNCHRONIZATION
        // =====================================================

        public ProductModel? GetProductById(int proId)
        {
            return GetProductsForSynchronization()
                .FirstOrDefault(p => p.ProId == proId);
        }


        // =====================================================
        // UPSERT PRODUCT FROM SYNCHRONIZATION
        // =====================================================

        public bool UpsertProductFromSynchronization(ProductModel product)
        {
            if (product == null)
            {
                throw new ArgumentNullException(nameof(product));
            }

            ProductModel? existing = GetProductById(product.ProId);

            if (existing != null)
            {
                return UpdateProductFromSynchronization(product);
            }

            PropertyInfo[] properties =
                typeof(ProductModel).GetProperties();

            string columns =
                string.Join(",", properties.Select(p => $"[{p.Name}]"));

            string parameters =
                string.Join(",", properties.Select(p => $"@{p.Name}"));

            string sql =
                $"INSERT INTO dbo.Product ({columns}) VALUES ({parameters});";

            using SqlConnection connection =
                new SqlConnection(_connectionString);

            using SqlCommand command =
                new SqlCommand(sql, connection);

            foreach (PropertyInfo property in properties)
            {
                object? value = property.GetValue(product);
                command.Parameters.AddWithValue(
                    "@" + property.Name,
                    value ?? DBNull.Value);
            }

            connection.Open();

            return command.ExecuteNonQuery() > 0;
        }


        // =====================================================
        // DELETE PRODUCT FROM SYNCHRONIZATION
        // =====================================================

        public bool DeleteProductFromSynchronization(int proId)
        {
            const string sql = @"
                DELETE FROM dbo.Product
                WHERE ProId = @ProId;
            ";

            using SqlConnection connection =
                new SqlConnection(_connectionString);

            using SqlCommand command =
                new SqlCommand(sql, connection);

            command.Parameters.AddWithValue("@ProId", proId);

            connection.Open();

            return command.ExecuteNonQuery() > 0;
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
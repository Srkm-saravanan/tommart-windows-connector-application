using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using Tommart_windows.Data;
using Tommart_windows.Models;

namespace Tommart_windows
{
    public partial class ProductsWindow : Window
    {
        // =====================================================
        // DATABASE SERVICE
        // =====================================================

        private readonly DatabaseService _databaseService;


        // =====================================================
        // PRODUCT CACHE
        // =====================================================

        private List<ProductModel> _allProducts =
            new List<ProductModel>();


        // =====================================================
        // CONSTRUCTOR
        // =====================================================

        public ProductsWindow()
        {
            InitializeComponent();

            _databaseService =
                new DatabaseService();

            Loaded += ProductsWindow_Loaded;
        }


        // =====================================================
        // WINDOW LOADED
        // =====================================================

        private void ProductsWindow_Loaded(
            object sender,
            RoutedEventArgs e)
        {
            LoadProducts();

            SearchTextBox.Focus();
        }


        // =====================================================
        // CUSTOM TITLE BAR
        // =====================================================

        private void TitleBar_MouseLeftButtonDown(
            object sender,
            MouseButtonEventArgs e)
        {
            if (e.LeftButton != MouseButtonState.Pressed)
            {
                return;
            }

            if (WindowState == WindowState.Maximized)
            {
                return;
            }

            DragMove();
        }


        // =====================================================
        // BACK
        // =====================================================

        private void Back_Click(
            object sender,
            RoutedEventArgs e)
        {
            Close();
        }


        // =====================================================
        // MINIMIZE
        // =====================================================

        private void Minimize_Click(
            object sender,
            RoutedEventArgs e)
        {
            WindowState =
                WindowState.Minimized;
        }


        // =====================================================
        // MAXIMIZE
        // =====================================================

        private void Maximize_Click(
            object sender,
            RoutedEventArgs e)
        {
            WindowState =
                WindowState == WindowState.Maximized
                    ? WindowState.Normal
                    : WindowState.Maximized;
        }


        // =====================================================
        // CLOSE
        // =====================================================

        private void Close_Click(
            object sender,
            RoutedEventArgs e)
        {
            Close();
        }


        // =====================================================
        // REFRESH
        // =====================================================

        private void Refresh_Click(
            object sender,
            RoutedEventArgs e)
        {
            LoadProducts();
        }


        // =====================================================
        // ADD PRODUCT
        // =====================================================

        private void AddProduct_Click(
            object sender,
            RoutedEventArgs e)
        {
            MessageBox.Show(
                "Product creation will be implemented after the database structure is fully mapped.",
                "Thomas Mart",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
        }


        // =====================================================
        // LOAD PRODUCTS
        // =====================================================

        private void LoadProducts()
        {
            try
            {
                List<ProductModel> products =
                    _databaseService.GetProducts();

                _allProducts =
                    products;

                ProductsGrid.ItemsSource =
                    _allProducts;

                UpdateProductCount(
                    _allProducts.Count);
            }
            catch (Microsoft.Data.SqlClient.SqlException ex)
            {
                MessageBox.Show(
                    "Could not load products from SQL Server.\n\n" +
                    "Error Number: " + ex.Number + "\n\n" +
                    ex.Message,
                    "Thomas Mart — Database Error",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    "Unexpected error while loading products.\n\n" +
                    ex.Message,
                    "Thomas Mart — Error",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
            }
        }


        // =====================================================
        // SEARCH
        // =====================================================

        private void SearchTextBox_TextChanged(
            object sender,
            System.Windows.Controls.TextChangedEventArgs e)
        {
            if (SearchTextBox == null)
            {
                return;
            }

            string search =
                SearchTextBox.Text.Trim();

            // -------------------------------------------------
            // EMPTY SEARCH
            // -------------------------------------------------

            if (string.IsNullOrWhiteSpace(search))
            {
                ProductsGrid.ItemsSource =
                    _allProducts;

                UpdateProductCount(
                    _allProducts.Count);

                return;
            }


            // -------------------------------------------------
            // NORMALIZED SEARCH
            // -------------------------------------------------

            string normalizedSearch =
                search.ToLowerInvariant();


            // -------------------------------------------------
            // FILTER CACHE
            // -------------------------------------------------

            List<ProductModel> filtered =
                _allProducts
                    .Where(product =>
                        Contains(
                            product.ProName,
                            normalizedSearch)

                        ||

                        Contains(
                            product.ProLName,
                            normalizedSearch)

                        ||

                        Contains(
                            product.ProPrnName,
                            normalizedSearch)

                        ||

                        Contains(
                            product.ProSName,
                            normalizedSearch)

                        ||

                        Contains(
                            product.ProCodeStr,
                            normalizedSearch)

                        ||

                        Contains(
                            product.ProHSN,
                            normalizedSearch)

                        ||

                        Contains(
                            product.ProBarcode,
                            normalizedSearch)

                        ||

                        product.ProCodeInt
                            .ToString()
                            .Contains(search)

                        ||

                        product.ProGId
                            .ToString()
                            .Contains(search)

                        ||

                        product.ProId
                            .ToString()
                            .Contains(search)
                    )
                    .ToList();


            ProductsGrid.ItemsSource =
                filtered;

            UpdateProductCount(
                filtered.Count);
        }


        // =====================================================
        // SEARCH HELPER
        // =====================================================

        private static bool Contains(
            string? value,
            string search)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return false;
            }

            return value
                .ToLowerInvariant()
                .Contains(search);
        }


        // =====================================================
        // UPDATE COUNT
        // =====================================================

        private void UpdateProductCount(
            int count)
        {
            ProductCountText.Text =
                count.ToString("N0");

            ProductsFooterText.Text =
                $"{count:N0} products shown.";
        }
    }
}
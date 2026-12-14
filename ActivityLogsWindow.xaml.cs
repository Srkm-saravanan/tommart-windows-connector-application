using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Tommart_windows.Models;
using Tommart_windows.Services;

namespace Tommart_windows
{
    public partial class ActivityLogsWindow : Window
    {
        private List<ActivityLogModel> _logs =
            new List<ActivityLogModel>();


        // =========================================================
        // CONSTRUCTOR
        // =========================================================

        public ActivityLogsWindow()
        {
            InitializeComponent();

            LoadLogs();
        }


        // =========================================================
        // LOAD LOGS
        // =========================================================

        private void LoadLogs()
        {
            _logs = ActivityLogService.Load();

            ApplyFilters();
        }


        // =========================================================
        // APPLY FILTERS
        // =========================================================

        private void ApplyFilters()
        {
            IEnumerable<ActivityLogModel> query = _logs;


            // -----------------------------------------------------
            // DIRECTION FILTER
            // -----------------------------------------------------

            if (DirectionFilter.SelectedItem is ComboBoxItem directionItem)
            {
                string direction =
                    directionItem.Content?.ToString() ?? "All";


                if (direction == "SQL Server → Firestore")
                {
                    query = query.Where(x =>
                        string.Equals(
                            x.Source,
                            "SQL Server",
                            StringComparison.OrdinalIgnoreCase)
                        &&
                        string.Equals(
                            x.Destination,
                            "Firestore",
                            StringComparison.OrdinalIgnoreCase));
                }


                else if (direction == "Firestore → SQL Server")
                {
                    query = query.Where(x =>
                        string.Equals(
                            x.Source,
                            "Firestore",
                            StringComparison.OrdinalIgnoreCase)
                        &&
                        string.Equals(
                            x.Destination,
                            "SQL Server",
                            StringComparison.OrdinalIgnoreCase));
                }
            }


            // -----------------------------------------------------
            // SORT
            // -----------------------------------------------------

            if (SortFilter.SelectedItem is ComboBoxItem sortItem)
            {
                string sort =
                    sortItem.Content?.ToString()
                    ?? "Newest first";


                if (sort == "Oldest first")
                {
                    query = query.OrderBy(
                        x => x.Timestamp);
                }
                else
                {
                    query = query.OrderByDescending(
                        x => x.Timestamp);
                }
            }


            // -----------------------------------------------------
            // RESULT
            // -----------------------------------------------------

            List<ActivityLogModel> result =
                query.ToList();


            ActivityGrid.ItemsSource = result;


            // -----------------------------------------------------
            // COUNT
            // -----------------------------------------------------

            LogCountText.Text =
                $"{result.Count:N0} transaction(s)";
        }


        // =========================================================
        // FILTER CHANGED
        // =========================================================

        private void Filter_Changed(
            object sender,
            SelectionChangedEventArgs e)
        {
            if (ActivityGrid != null)
            {
                ApplyFilters();
            }
        }


        // =========================================================
        // REFRESH
        // =========================================================

        private void Refresh_Click(
            object sender,
            RoutedEventArgs e)
        {
            LoadLogs();
        }


        // =========================================================
        // CLEAR LOGS
        // =========================================================

        private void Clear_Click(
            object sender,
            RoutedEventArgs e)
        {
            MessageBoxResult answer =
                MessageBox.Show(
                    "Delete all locally stored activity logs?\n\n" +
                    "This does not change SQL Server or Firestore.",
                    "Thomas Mart — Clear Activity Logs",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Warning);


            if (answer != MessageBoxResult.Yes)
            {
                return;
            }


            ActivityLogService.Clear();

            LoadLogs();
        }


        // =========================================================
        // TITLE BAR DRAG
        // =========================================================

        private void TitleBar_MouseLeftButtonDown(
            object sender,
            MouseButtonEventArgs e)
        {
            if (e.LeftButton == MouseButtonState.Pressed &&
                WindowState != WindowState.Maximized)
            {
                DragMove();
            }
        }


        // =========================================================
        // MINIMIZE
        // =========================================================

        private void Minimize_Click(
            object sender,
            RoutedEventArgs e)
        {
            WindowState = WindowState.Minimized;
        }


        // =========================================================
        // MAXIMIZE
        // =========================================================

        private void Maximize_Click(
            object sender,
            RoutedEventArgs e)
        {
            WindowState =
                WindowState == WindowState.Maximized
                    ? WindowState.Normal
                    : WindowState.Maximized;
        }


        // =========================================================
        // CLOSE
        // =========================================================

        private void Close_Click(
            object sender,
            RoutedEventArgs e)
        {
            Close();
        }
    }
}
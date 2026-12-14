using System;
using System.Windows;

namespace Tommart_windows
{
    public partial class SyncStatusWindow : Window
    {
        public SyncStatusWindow()
        {
            InitializeComponent();
        }


        // =====================================================
        // SET STATUS
        // =====================================================

        public void SetStatus(string message)
        {
            Dispatcher.Invoke(() =>
            {
                StatusText.Text = message;
            });
        }


        // =====================================================
        // SET PROGRESS
        // =====================================================

        public void SetProgress(
            double percentage)
        {
            Dispatcher.Invoke(() =>
            {
                SyncProgress.Value =
                    Math.Max(
                        0,
                        Math.Min(
                            100,
                            percentage));
            });
        }


        // =====================================================
        // ADD LOG
        // =====================================================

        public void AddLog(string message)
        {
            Dispatcher.Invoke(() =>
            {
                LogText.Text +=
                    $"[{DateTime.Now:HH:mm:ss}] {message}\n";

                LogScrollViewer.ScrollToEnd();
            });
        }


        // =====================================================
        // SUCCESS
        // =====================================================

        public void ShowSuccess(string message)
        {
            Dispatcher.Invoke(() =>
            {
                SyncProgress.Value = 100;

                StatusText.Text =
                    message;

                AddLog(message);

                CloseButton.IsEnabled =
                    true;
            });
        }


        // =====================================================
        // ERROR
        // =====================================================

        public void ShowError(string message)
        {
            Dispatcher.Invoke(() =>
            {
                StatusText.Text =
                    "Synchronization failed.";

                AddLog(
                    "ERROR: " +
                    message);

                CloseButton.IsEnabled =
                    true;
            });
        }


        // =====================================================
        // CLOSE
        // =====================================================

        private void CloseButton_Click(
            object sender,
            RoutedEventArgs e)
        {
            Close();
        }
    }
}
using System;
using System.Windows;
using System.Windows.Input;
using Tommart_windows.Data;
using Tommart_windows.Firebase;
using Tommart_windows.Services;

namespace Tommart_windows
{
    public partial class MainWindow : Window
    {
        // =====================================================
        // DATABASE SERVICE
        // =====================================================

        private readonly DatabaseService _databaseService;


        // =====================================================
        // FIREBASE SERVICE
        // =====================================================

        private FirebaseService? _firebaseService;


        // =====================================================
        // SYNCHRONIZATION ENGINE
        // =====================================================

        private SynchronizationService? _synchronizationService;


        // =====================================================
        // CONSTRUCTOR
        // =====================================================

        public MainWindow()
        {
            InitializeComponent();

            // -------------------------------------------------
            // SQL SERVER
            // -------------------------------------------------

            _databaseService =
                new DatabaseService();


            // -------------------------------------------------
            // FIREBASE + SYNCHRONIZATION ENGINE
            // -------------------------------------------------

            InitializeFirebase();
        }


        // =====================================================
        // INITIALIZE FIREBASE
        // =====================================================

        private void InitializeFirebase()
        {
            try
            {
                _firebaseService =
                    new FirebaseService();

                // -------------------------------------------------
                // CREATE SYNCHRONIZATION ENGINE
                // -------------------------------------------------

                _synchronizationService =
                    new SynchronizationService(
                        _databaseService,
                        _firebaseService);
            }
            catch (Exception ex)
            {
                _firebaseService = null;
                _synchronizationService = null;

                MessageBox.Show(
                    "Firebase initialization failed.\n\n" +
                    ex.Message +
                    "\n\n" +
                    "Make sure:\n" +
                    "1. Firebase/serviceAccount.json exists.\n" +
                    "2. The JSON contains project_id.\n" +
                    "3. The file is copied to the application output folder.",
                    "Thomas Mart — Firebase Error",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
            }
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
        // DASHBOARD
        // =====================================================

        private void Dashboard_Click(
            object sender,
            RoutedEventArgs e)
        {
            PageTitle.Text =
                "Dashboard";
        }


        // =====================================================
        // PRODUCTS
        // =====================================================

        private void Products_Click(
            object sender,
            RoutedEventArgs e)
        {
            PageTitle.Text =
                "Products";

            ProductsWindow productsWindow =
                new ProductsWindow();

            productsWindow.Owner =
                this;

            productsWindow.ShowDialog();

            PageTitle.Text =
                "Dashboard";
        }


        // =====================================================
        // ORDERS
        // =====================================================

        private void Orders_Click(
            object sender,
            RoutedEventArgs e)
        {
            PageTitle.Text =
                "Orders";

            MessageBox.Show(
                "Orders page will be built in the next UI stage.",
                "Thomas Mart",
                MessageBoxButton.OK,
                MessageBoxImage.Information);

            PageTitle.Text =
                "Dashboard";
        }


        // =====================================================
        // INVENTORY
        // =====================================================

        private void Inventory_Click(
            object sender,
            RoutedEventArgs e)
        {
            PageTitle.Text =
                "Inventory";

            MessageBox.Show(
                "Inventory page will be built after we identify the actual inventory tables used by NSSOFT.",
                "Thomas Mart",
                MessageBoxButton.OK,
                MessageBoxImage.Information);

            PageTitle.Text =
                "Dashboard";
        }


        // =====================================================
        // SYNC CENTER
        // =====================================================

        private void Sync_Click(
            object sender,
            RoutedEventArgs e)
        {
            PageTitle.Text =
                "Sync Center";

            MessageBox.Show(
                "Synchronization Engine\n\n" +
                "SQL Server ↔ Desktop ↔ Firestore\n\n" +
                "The synchronization engine is connected.",
                "Thomas Mart — Sync Center",
                MessageBoxButton.OK,
                MessageBoxImage.Information);

            PageTitle.Text =
                "Dashboard";
        }


        // =====================================================
        // DATABASE
        // =====================================================

        private void Database_Click(
            object sender,
            RoutedEventArgs e)
        {
            PageTitle.Text =
                "Database";

            TestDatabaseConnection();

            PageTitle.Text =
                "Dashboard";
        }


        // =====================================================
        // FIRESTORE
        // =====================================================

        private async void Firestore_Click(
            object sender,
            RoutedEventArgs e)
        {
            PageTitle.Text =
                "Firestore";

            await TestFirebaseConnectionAsync();

            PageTitle.Text =
                "Dashboard";
        }


        // =====================================================
        // ACTIVITY LOGS
        // =====================================================

        private void Logs_Click(
            object sender,
            RoutedEventArgs e)
        {
            PageTitle.Text =
                "Activity Logs";

            ActivityLogsWindow logsWindow =
                new ActivityLogsWindow();

            logsWindow.Owner = this;
            logsWindow.ShowDialog();

            PageTitle.Text =
                "Dashboard";
        }


        // =====================================================
        // SETTINGS
        // =====================================================

        private void Settings_Click(
            object sender,
            RoutedEventArgs e)
        {
            PageTitle.Text =
                "Settings";

            MessageBox.Show(
                "Settings will be implemented after the database and synchronization architecture is established.",
                "Thomas Mart",
                MessageBoxButton.OK,
                MessageBoxImage.Information);

            PageTitle.Text =
                "Dashboard";
        }


        // =====================================================
        // REFRESH
        // =====================================================

        private void Refresh_Click(
            object sender,
            RoutedEventArgs e)
        {
            TestDatabaseConnection();
        }


        // =====================================================
        // SYNC NOW
        // =====================================================

        private async void SyncNow_Click(
     object sender,
     RoutedEventArgs e)
        {
            if (_synchronizationService == null)
            {
                MessageBox.Show(
                    "Synchronization Engine is not initialized.\n\n" +
                    "Please check the Firebase configuration.",
                    "Thomas Mart — Sync Error",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);

                return;
            }

            System.Windows.Controls.Button? button =
                sender as System.Windows.Controls.Button;

            SyncStatusWindow? statusWindow = null;

            try
            {
                if (button != null)
                {
                    button.IsEnabled = false;
                }

                // -------------------------------------------------
                // OPEN STATUS WINDOW
                // -------------------------------------------------

                statusWindow =
                    new SyncStatusWindow();

                statusWindow.Owner = this;

                statusWindow.Show();

                // -------------------------------------------------
                // RUN INCREMENTAL SYNCHRONIZATION
                // -------------------------------------------------

                SyncResult result =
                    await _synchronizationService
                        .RunSynchronizationAsync();

                // -------------------------------------------------
                // HANDLE SYNCHRONIZATION RESULT
                // -------------------------------------------------

                if (statusWindow.IsVisible)
                {
                    statusWindow.Close();
                }

                // IMPORTANT:
                // SynchronizationService returns Success=false when a
                // Firestore write fails. The old MainWindow ignored this
                // flag and always displayed "completed successfully".
                if (!result.Success)
                {
                    MessageBox.Show(
                        result.Message,
                        "Thomas Mart — Synchronization Failed",
                        MessageBoxButton.OK,
                        MessageBoxImage.Error);

                    return;
                }

                MessageBox.Show(
                    "Synchronization completed successfully.\n\n" +

                    "SQL Server ↔ Firestore\n\n" +

                    "SQL products: " +
                    result.SqlProductCount.ToString("N0") +

                    "\nFirestore products: " +
                    result.FirestoreProductCount.ToString("N0") +

                    "\n\nAdded: " +
                    result.ProductsAdded.ToString("N0") +

                    "\nUpdated: " +
                    result.ProductsUpdated.ToString("N0") +

                    "\nDeleted: " +
                    result.ProductsDeleted.ToString("N0") +

                    "\nUnchanged: " +
                    result.ProductsUnchanged.ToString("N0"),

                    "Thomas Mart — Sync Complete",

                    MessageBoxButton.OK,
                    MessageBoxImage.Information);

            }
            catch (Exception ex)
            {
                if (statusWindow != null &&
                    statusWindow.IsVisible)
                {
                    statusWindow.Close();
                }

                MessageBox.Show(
                    "Synchronization failed.\n\n" +
                    ex.Message,

                    "Thomas Mart — Sync Error",

                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
            }
            finally
            {
                if (button != null)
                {
                    button.IsEnabled = true;
                }
            }
        }


        // =====================================================
        // AUTO SYNC TOGGLE
        // =====================================================

        private async void AutoSyncToggle_Checked(
            object sender,
            RoutedEventArgs e)
        {
            if (_synchronizationService == null)
            {
                AutoSyncToggle.IsChecked = false;
                return;
            }

            try
            {
                AutoSyncToggle.IsEnabled = false;
                AutoSyncStatusText.Text = "STARTING";

                _synchronizationService.AutoSyncStatusChanged -=
                    SynchronizationService_AutoSyncStatusChanged;

                _synchronizationService.AutoSyncStatusChanged +=
                    SynchronizationService_AutoSyncStatusChanged;

                await _synchronizationService.StartAutoSyncAsync();

                AutoSyncStatusText.Text = "ON";
            }
            catch (Exception ex)
            {
                AutoSyncStatusText.Text = "ERROR";
                AutoSyncToggle.IsChecked = false;

                MessageBox.Show(
                    "Automatic synchronization could not be started.\n\n" +
                    ex.Message,
                    "Thomas Mart — Auto Sync Error",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
            }
            finally
            {
                AutoSyncToggle.IsEnabled = true;
            }
        }

        private async void AutoSyncToggle_Unchecked(
            object sender,
            RoutedEventArgs e)
        {
            if (_synchronizationService == null)
            {
                AutoSyncStatusText.Text = "OFF";
                return;
            }

            try
            {
                AutoSyncToggle.IsEnabled = false;
                AutoSyncStatusText.Text = "STOPPING";

                await _synchronizationService.StopAutoSyncAsync();

                AutoSyncStatusText.Text = "OFF";
            }
            catch (Exception ex)
            {
                AutoSyncStatusText.Text = "ERROR";

                MessageBox.Show(
                    "Automatic synchronization could not be stopped cleanly.\n\n" +
                    ex.Message,
                    "Thomas Mart — Auto Sync Error",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
            }
            finally
            {
                AutoSyncToggle.IsEnabled = true;
            }
        }

        private void SynchronizationService_AutoSyncStatusChanged(
            string message)
        {
            Dispatcher.Invoke(() =>
            {
                if (AutoSyncToggle.IsChecked == true &&
                    _synchronizationService?.IsAutoSyncRunning == true)
                {
                    AutoSyncStatusText.Text = "ON";
                }
            });
        }


        // =====================================================
        // TEST FIRESTORE CONNECTION
        // =====================================================

        private async System.Threading.Tasks.Task
            TestFirebaseConnectionAsync()
        {
            if (_firebaseService == null)
            {
                MessageBox.Show(
                    "Firebase is not initialized.\n\n" +
                    "Check Firebase/serviceAccount.json.",
                    "Thomas Mart — Firebase",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);

                return;
            }

            try
            {
                bool connected =
                    await _firebaseService
                        .TestConnectionAsync();

                if (connected)
                {
                    MessageBox.Show(
                        "Firestore connection successful!\n\n" +
                        "Project: " +
                        _firebaseService.GetProjectId() +
                        "\n\n" +
                        "Status: Connected",
                        "Thomas Mart — Firestore Connected",
                        MessageBoxButton.OK,
                        MessageBoxImage.Information);
                }
                else
                {
                    MessageBox.Show(
                        "Firestore connection failed.\n\n" +
                        "Project: " +
                        _firebaseService.GetProjectId(),
                        "Thomas Mart — Firestore Error",
                        MessageBoxButton.OK,
                        MessageBoxImage.Error);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    "Unexpected Firestore error.\n\n" +
                    ex.Message,
                    "Thomas Mart — Firebase Error",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
            }
        }


        // =====================================================
        // TEST DATABASE CONNECTION
        // =====================================================

        private void TestDatabaseConnection()
        {
            try
            {
                bool connected =
                    _databaseService.TestConnection(
                        out string message);

                if (connected)
                {
                    int productCount =
                        _databaseService.GetProductCount();

                    MessageBox.Show(
                        message +
                        "\n\n" +
                        "Product Table: dbo.Product\n" +
                        "Products: " +
                        productCount.ToString("N0"),
                        "Thomas Mart — Database Connected",
                        MessageBoxButton.OK,
                        MessageBoxImage.Information);
                }
                else
                {
                    MessageBox.Show(
                        message,
                        "Thomas Mart — SQL Server Error",
                        MessageBoxButton.OK,
                        MessageBoxImage.Error);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    "Unexpected error while testing SQL Server.\n\n" +
                    ex.Message,
                    "Thomas Mart — Error",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
            }
        }
        protected override async void OnClosed(EventArgs e)
        {
            if (_synchronizationService != null)
            {
                try
                {
                    await _synchronizationService.StopAutoSyncAsync();
                }
                catch
                {
                }

                _synchronizationService.AutoSyncStatusChanged -=
                    SynchronizationService_AutoSyncStatusChanged;
            }

            base.OnClosed(e);
        }

    }
}
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using Tommart.Sync.Core.Models;
using Tommart.Sync.Core.Services;
using Tommart_windows.Data;
using Tommart_windows.Firebase;
using Tommart_windows.Models;
using Tommart_windows.Services;

namespace Tommart_windows
{
    public partial class MainWindow : Window
    {
        private readonly SingleInstanceGuard _instanceGuard = new SingleInstanceGuard();
        private readonly DatabaseService _databaseService = new DatabaseService();
        private FirebaseService? _firebaseService;
        private SynchronizationService? _synchronizationService;

        private bool _closingShutdownCompleted;
        private bool _isManualSyncInFlight;
        private bool _sqlConnected;
        private bool _cloudConnected;
        private string _sqlStatusSummary = "Not checked yet";
        private string _cloudStatusSummary = "Not configured";
        private SyncResult? _lastSyncResult;

        public MainWindow()
        {
            InitializeComponent();

            if (!_instanceGuard.TryAcquire())
            {
                MessageBox.Show(
                    "Another instance of ThomasMart Sync is already running on this computer.",
                    "Thomas Mart — Instance Already Running",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
                Application.Current?.Shutdown();
                return;
            }

            if (App.StartMinimized)
            {
                WindowState = WindowState.Minimized;
            }

            InitializeFirebase();
            RefreshDashboardStatus();
        }

        private void InitializeFirebase()
        {
            var options = new SyncExecutionOptions
            {
                Mode = SyncExecutionMode.DryRun
            };

            try
            {
                _firebaseService = new FirebaseService(options);

                if (_firebaseService.IsBlockedByBoundary)
                {
                    _synchronizationService = null;
                    _cloudConnected = false;
                    _cloudStatusSummary = LogSanitizer.Sanitize(_firebaseService.BoundaryReason, 160);
                    return;
                }

                _synchronizationService = new SynchronizationService(
                    _databaseService,
                    _firebaseService,
                    options);

                _synchronizationService.AutoSyncStatusChanged +=
                    SynchronizationService_AutoSyncStatusChanged;
                _synchronizationService.LifecycleStateChanged +=
                    SynchronizationService_LifecycleStateChanged;
            }
            catch (Exception ex)
            {
                _firebaseService = null;
                _synchronizationService = null;
                _cloudConnected = false;
                _cloudStatusSummary = LogSanitizer.Sanitize(ex.Message, 160);
            }
        }

        private void RefreshDashboardStatus()
        {
            string dbName = _databaseService.GetTargetDatabaseName();
            SqlDbNameText.Text = string.IsNullOrWhiteSpace(dbName) ? "SQL Server" : dbName;

            BoundaryValidationResult sqlBoundary = ExecutionBoundaryGuard.ValidateSqlTarget(
                new SyncExecutionOptions { Mode = SyncExecutionMode.DryRun },
                dbName,
                allowAuthorizedReadOnlyLiveDryRun: false);

            if (!sqlBoundary.IsAllowed)
            {
                SqlStatusText.Text = "Guarded";
                SqlStatusText.Foreground = GetThemeBrush("WarningBrush");
                SqlStatusDot.Fill = GetThemeBrush("WarningBrush");
                HealthSqlStatusText.Text = "Production Guarded";
                HealthSqlStatusText.Foreground = GetThemeBrush("WarningBrush");
                SqlCheckedText.Text = LogSanitizer.Sanitize(sqlBoundary.Reason, 100);
            }
            else if (_sqlConnected)
            {
                SqlStatusText.Text = "Connected";
                SqlStatusText.Foreground = GetThemeBrush("SuccessBrush");
                SqlStatusDot.Fill = GetThemeBrush("SuccessBrush");
                HealthSqlStatusText.Text = "Connected";
                HealthSqlStatusText.Foreground = GetThemeBrush("SuccessBrush");
                SqlCheckedText.Text = _sqlStatusSummary;
            }
            else
            {
                SqlStatusText.Text = "Unchecked";
                SqlStatusText.Foreground = GetThemeBrush("SecondaryTextBrush");
                SqlStatusDot.Fill = GetThemeBrush("WarningBrush");
                HealthSqlStatusText.Text = "Unchecked";
                HealthSqlStatusText.Foreground = GetThemeBrush("WarningBrush");
                SqlCheckedText.Text = _sqlStatusSummary;
            }

            if (_firebaseService == null)
            {
                CloudTargetText.Text = "THOMAS MART CLOUD";
                CloudStatusText.Text = "Not configured";
                CloudStatusText.Foreground = GetThemeBrush("WarningBrush");
                CloudStatusDot.Fill = GetThemeBrush("WarningBrush");
                CloudSubStatusText.Text = _cloudStatusSummary;
                HealthCloudStatusText.Text = "Not configured";
                HealthCloudStatusText.Foreground = GetThemeBrush("WarningBrush");
            }
            else if (_firebaseService.IsBlockedByBoundary)
            {
                CloudTargetText.Text = _firebaseService.GetProjectId();
                CloudStatusText.Text = "Guarded";
                CloudStatusText.Foreground = GetThemeBrush("WarningBrush");
                CloudStatusDot.Fill = GetThemeBrush("WarningBrush");
                CloudSubStatusText.Text = LogSanitizer.Sanitize(_firebaseService.BoundaryReason, 120);
                HealthCloudStatusText.Text = "Production Guarded";
                HealthCloudStatusText.Foreground = GetThemeBrush("WarningBrush");
            }
            else
            {
                CloudTargetText.Text = _firebaseService.GetProjectId();
                CloudStatusText.Text = _cloudConnected ? "Connected" : "Ready";
                CloudStatusText.Foreground = GetThemeBrush("SuccessBrush");
                CloudStatusDot.Fill = GetThemeBrush("SuccessBrush");
                CloudSubStatusText.Text = _cloudConnected ? "Isolated cloud reachable" : _firebaseService.BoundaryReason;
                HealthCloudStatusText.Text = _cloudConnected ? "Connected" : "Ready";
                HealthCloudStatusText.Foreground = GetThemeBrush("SuccessBrush");
            }

            SyncStateLoadResult checkpoint = SyncStateStore.LoadState();
            DateTimeOffset? lastSync = _synchronizationService?.LastSuccessfulCatalogSyncUtc ?? checkpoint.State.LastSuccessfulSyncUtc;
            string lastSyncDisplay = lastSync.HasValue
                ? "Last sync: " + lastSync.Value.ToLocalTime().ToString("dd-MM-yyyy HH:mm:ss")
                : "Last sync: Never";

            bool inSafeRecovery = checkpoint.WasCorrupt ||
                                  checkpoint.State.SafeRecoveryMode ||
                                  _synchronizationService?.LifecycleState == SyncLifecycleState.SafeRecovery;

            if (inSafeRecovery)
            {
                TopStatusText.Text = "Safe Recovery Mode";
                TopStatusDot.Fill = GetThemeBrush("DangerBrush");
                SyncEngineStatusText.Text = "SAFE RECOVERY";
                SyncEngineBadgeText.Text = "Recovery";
                SyncEngineBadgeText.Foreground = GetThemeBrush("DangerBrush");
                SyncEngineBadgeDot.Fill = GetThemeBrush("DangerBrush");
                SyncEngineDetailText.Text = LogSanitizer.Sanitize(
                    checkpoint.ErrorMessage ?? checkpoint.State.SafeRecoveryReason ?? "Checkpoint recovery required.",
                    120);
                NextStepText.Text = "Safe Recovery Mode active: no automatic SQL or cloud changes will run. Inspect Activity Logs and verify checkpoint evidence before resuming.";
            }
            else if (_synchronizationService == null)
            {
                TopStatusText.Text = "Dry-Run / Guarded";
                TopStatusDot.Fill = GetThemeBrush("WarningBrush");
                SyncEngineStatusText.Text = "GUARDED";
                SyncEngineBadgeText.Text = "Dry-Run";
                SyncEngineBadgeText.Foreground = GetThemeBrush("WarningBrush");
                SyncEngineBadgeDot.Fill = GetThemeBrush("WarningBrush");
                SyncEngineDetailText.Text = lastSyncDisplay;
                NextStepText.Text = !sqlBoundary.IsAllowed
                    ? sqlBoundary.Reason
                    : _cloudStatusSummary;
            }
            else
            {
                bool isDryRun = _synchronizationService.ExecutionMode == SyncExecutionMode.DryRun;
                SyncModeBadgeText.Text = isDryRun ? "MODE: DRY-RUN (NO WRITES)" : "MODE: ISOLATED DEV";
                SyncNowButton.Content = isDryRun ? "Sync Now (Dry-Run)" : "Sync Now";

                TopStatusText.Text = isDryRun ? "Dry-Run Mode Ready" : "Isolated Dev Ready";
                TopStatusDot.Fill = GetThemeBrush("SuccessBrush");
                SyncEngineStatusText.Text = _synchronizationService.IsAutoSyncRunning
                    ? (isDryRun ? "AUTO DRY-RUN" : "AUTO SYNC ON")
                    : (isDryRun ? "DRY-RUN READY" : "READY");
                SyncEngineBadgeText.Text = _synchronizationService.IsAutoSyncRunning ? "Running" : (isDryRun ? "Dry-Run" : "Ready");
                SyncEngineBadgeText.Foreground = GetThemeBrush("SuccessBrush");
                SyncEngineBadgeDot.Fill = GetThemeBrush("SuccessBrush");
                SyncEngineDetailText.Text = lastSyncDisplay;
                NextStepText.Text = isDryRun
                    ? "Dry-Run mode is active: running Sync Now simulates catalog diffs without changing SQL Server or Firestore. Physical NSSOFT billing remains independent."
                    : "Isolated development sync is ready. Physical NSSOFT billing remains independent.";
            }

            if (_lastSyncResult != null)
            {
                SqlToCloudCountText.Text = (_lastSyncResult.ProductsAdded + _lastSyncResult.ProductsUpdated).ToString("N0");
                CloudToSqlCountText.Text = _lastSyncResult.ProductsUpdatedFromFirestore.ToString("N0");
                PendingOrSkippedCountText.Text = (_lastSyncResult.ProductsConflicts + _lastSyncResult.ProductsSkipped).ToString("N0");
            }
            else
            {
                PendingOrSkippedCountText.Text = checkpoint.State.QuarantinedConflicts.Count.ToString("N0");
            }

            SuccessfulOpsCountText.Text = checkpoint.State.Products.Count.ToString("N0");
            RefreshRecentActivityCards();
        }

        private void RefreshRecentActivityCards()
        {
            List<ActivityLogModel> recent = ActivityLogService.Load();

            SetActivityRow(
                recent.Count > 0 ? recent[0] : null,
                RecentActivity1Title,
                RecentActivity1Detail,
                RecentActivity1Time,
                "System initialized",
                "Safe Dry-Run foundation active",
                "Now");

            SetActivityRow(
                recent.Count > 1 ? recent[1] : null,
                RecentActivity2Title,
                RecentActivity2Detail,
                RecentActivity2Time,
                "Billing independence",
                "NSSOFT physical counter remains independent",
                "Active");

            SetActivityRow(
                recent.Count > 2 ? recent[2] : null,
                RecentActivity3Title,
                RecentActivity3Detail,
                RecentActivity3Time,
                "Safety foundation",
                "Hard deletes & stock mutations disabled",
                "Ready");
        }

        private static void SetActivityRow(
            ActivityLogModel? item,
            System.Windows.Controls.TextBlock titleBlock,
            System.Windows.Controls.TextBlock detailBlock,
            System.Windows.Controls.TextBlock timeBlock,
            string fallbackTitle,
            string fallbackDetail,
            string fallbackTime)
        {
            if (item == null)
            {
                titleBlock.Text = fallbackTitle;
                detailBlock.Text = fallbackDetail;
                timeBlock.Text = fallbackTime;
                return;
            }

            string label = string.IsNullOrWhiteSpace(item.ProductName)
                ? item.Action
                : $"{item.Action}: {item.ProductName}";
            titleBlock.Text = LogSanitizer.Sanitize(label, 70);
            detailBlock.Text = LogSanitizer.Sanitize(item.Details, 110);
            timeBlock.Text = item.Timestamp.ToString("HH:mm:ss");
        }

        private Brush GetThemeBrush(string key) =>
            (Brush)FindResource(key);

        private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.LeftButton != MouseButtonState.Pressed || WindowState == WindowState.Maximized)
            {
                return;
            }

            DragMove();
        }

        private void Minimize_Click(object sender, RoutedEventArgs e) =>
            WindowState = WindowState.Minimized;

        private void Maximize_Click(object sender, RoutedEventArgs e) =>
            WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

        private void Close_Click(object sender, RoutedEventArgs e) =>
            Close();

        private void Dashboard_Click(object sender, RoutedEventArgs e)
        {
            PageTitle.Text = "Dashboard";
            RefreshDashboardStatus();
        }

        private void Products_Click(object sender, RoutedEventArgs e)
        {
            PageTitle.Text = "Products";
            var productsWindow = new ProductsWindow { Owner = this };
            productsWindow.ShowDialog();
            PageTitle.Text = "Dashboard";
        }

        private void Orders_Click(object sender, RoutedEventArgs e)
        {
            PageTitle.Text = "Orders";
            MessageBox.Show(
                "Orders and billing synchronization remain disabled until NSSOFT SQL schema discovery is completed in Phase 8C.2B.",
                "Thomas Mart",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            PageTitle.Text = "Dashboard";
        }

        private void Inventory_Click(object sender, RoutedEventArgs e)
        {
            PageTitle.Text = "Inventory";
            MessageBox.Show(
                "Inventory synchronization remains intentionally disabled until NSSOFT stock/billing tables are verified in Phase 8C.2B.",
                "Thomas Mart",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            PageTitle.Text = "Dashboard";
        }

        private void Sync_Click(object sender, RoutedEventArgs e)
        {
            PageTitle.Text = "Sync Center";
            RefreshDashboardStatus();
            MessageBox.Show(
                "Synchronization Engine Status\n\n" +
                $"Lifecycle: {_synchronizationService?.LifecycleState.ToString() ?? "Guarded"}\n" +
                $"Mode: {_synchronizationService?.ExecutionMode.ToString() ?? "DryRun"}\n" +
                $"Quarantined conflicts: {_synchronizationService?.UnresolvedConflictCount ?? 0}\n\n" +
                "Physical NSSOFT billing operates independently.",
                "Thomas Mart — Sync Center",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            PageTitle.Text = "Dashboard";
        }

        private void Database_Click(object sender, RoutedEventArgs e)
        {
            PageTitle.Text = "Database";
            TestDatabaseConnection();
            PageTitle.Text = "Dashboard";
        }

        private async void Firestore_Click(object sender, RoutedEventArgs e)
        {
            PageTitle.Text = "Firestore";
            await TestFirebaseConnectionAsync();
            PageTitle.Text = "Dashboard";
        }

        private void Logs_Click(object sender, RoutedEventArgs e)
        {
            PageTitle.Text = "Activity Logs";
            var logsWindow = new ActivityLogsWindow { Owner = this };
            logsWindow.ShowDialog();
            RefreshDashboardStatus();
            PageTitle.Text = "Dashboard";
        }

        private void Settings_Click(object sender, RoutedEventArgs e)
        {
            PageTitle.Text = "Settings";
            MessageBox.Show(
                "Connector Settings\n\n" +
                "• Execution mode is currently locked to safe Dry-Run / isolated targets.\n" +
                "• Inventory & mobile POS creation remain gated until Phase 8C.2B SQL discovery.",
                "Thomas Mart — Settings",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            PageTitle.Text = "Dashboard";
        }

        private void Refresh_Click(object sender, RoutedEventArgs e)
        {
            TestDatabaseConnection();
        }

        private async void SyncNow_Click(object sender, RoutedEventArgs e)
        {
            if (_isManualSyncInFlight)
            {
                return;
            }

            if (_synchronizationService == null)
            {
                RefreshDashboardStatus();
                MessageBox.Show(
                    "Synchronization cannot run right now because the environment safety boundary is active:\n\n" +
                    NextStepText.Text,
                    "Thomas Mart — Safety Boundary",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
                return;
            }

            if (_synchronizationService.IsAutoSyncRunning)
            {
                MessageBox.Show(
                    "Auto Sync is currently running. Turn Auto Sync OFF before running a manual sync.",
                    "Thomas Mart — Sync Busy",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
                return;
            }

            _isManualSyncInFlight = true;
            SyncStatusWindow? statusWindow = null;

            try
            {
                SyncNowButton.IsEnabled = false;
                AutoSyncToggle.IsEnabled = false;
                TopStatusText.Text = "Synchronizing...";

                statusWindow = new SyncStatusWindow { Owner = this };
                statusWindow.SetStatus("Running safe catalog synchronization (" + _synchronizationService.ExecutionMode + ")...");
                statusWindow.SetProgress(20);
                statusWindow.Show();

                SyncResult result = await _synchronizationService.RunSynchronizationAsync();
                _lastSyncResult = result;

                if (statusWindow.IsVisible)
                {
                    statusWindow.Close();
                }

                RefreshDashboardStatus();

                if (result.WasSkippedDueToOverlap)
                {
                    MessageBox.Show(
                        result.Message,
                        "Thomas Mart — Sync Already Running",
                        MessageBoxButton.OK,
                        MessageBoxImage.Information);
                    return;
                }

                if (!result.Success)
                {
                    MessageBox.Show(
                        result.Message,
                        result.IsSafeRecoveryMode
                            ? "Thomas Mart — Safe Recovery Mode"
                            : "Thomas Mart — Synchronization Failed",
                        MessageBoxButton.OK,
                        MessageBoxImage.Error);
                    return;
                }

                string modeBanner = result.IsDryRun
                    ? "DRY-RUN COMPLETE (Zero SQL or Firestore writes were performed)\n\n"
                    : "Synchronization completed successfully.\n\n";

                MessageBox.Show(
                    modeBanner +
                    "SQL Server ↔ Firestore\n\n" +
                    "SQL products: " + result.SqlProductCount.ToString("N0") +
                    "\nFirestore products: " + result.FirestoreProductCount.ToString("N0") +
                    "\n\nAdded: " + result.ProductsAdded.ToString("N0") +
                    "\nUpdated (SQL → Cloud): " + result.ProductsUpdated.ToString("N0") +
                    "\nUpdated (Cloud → SQL): " + result.ProductsUpdatedFromFirestore.ToString("N0") +
                    "\nSoft-Deactivated: " + result.ProductsSoftDeactivated.ToString("N0") +
                    "\nQuarantined Conflicts: " + result.ProductsConflicts.ToString("N0") +
                    "\nSkipped / Guarded: " + result.ProductsSkipped.ToString("N0") +
                    "\nUnchanged: " + result.ProductsUnchanged.ToString("N0"),
                    result.IsDryRun ? "Thomas Mart — Dry-Run Complete" : "Thomas Mart — Sync Complete",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                if (statusWindow != null && statusWindow.IsVisible)
                {
                    statusWindow.Close();
                }

                string safeError = LogSanitizer.Sanitize(ex.Message);
                NextStepText.Text = "Sync failed safely: " + safeError;
                MessageBox.Show(
                    "Synchronization failed.\n\n" + safeError,
                    "Thomas Mart — Sync Error",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
            }
            finally
            {
                _isManualSyncInFlight = false;
                SyncNowButton.IsEnabled = true;
                AutoSyncToggle.IsEnabled = true;
                RefreshDashboardStatus();
            }
        }

        private async void AutoSyncToggle_Checked(object sender, RoutedEventArgs e)
        {
            if (_synchronizationService == null || _isManualSyncInFlight)
            {
                AutoSyncToggle.IsChecked = false;
                RefreshDashboardStatus();
                return;
            }

            try
            {
                AutoSyncToggle.IsEnabled = false;
                SyncNowButton.IsEnabled = false;
                AutoSyncStatusText.Text = "STARTING";

                await _synchronizationService.StartAutoSyncAsync();

                AutoSyncStatusText.Text = _synchronizationService.ExecutionMode == SyncExecutionMode.DryRun
                    ? "ON (DRY-RUN)"
                    : "ON";
                RefreshDashboardStatus();
            }
            catch (Exception ex)
            {
                AutoSyncStatusText.Text = "ERROR";
                AutoSyncToggle.IsChecked = false;
                SyncNowButton.IsEnabled = true;
                RefreshDashboardStatus();

                MessageBox.Show(
                    "Automatic synchronization could not be started.\n\n" + LogSanitizer.Sanitize(ex.Message),
                    "Thomas Mart — Auto Sync Error",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
            }
            finally
            {
                AutoSyncToggle.IsEnabled = true;
            }
        }

        private async void AutoSyncToggle_Unchecked(object sender, RoutedEventArgs e)
        {
            if (_synchronizationService == null)
            {
                AutoSyncStatusText.Text = "OFF";
                SyncNowButton.IsEnabled = true;
                return;
            }

            try
            {
                AutoSyncToggle.IsEnabled = false;
                AutoSyncStatusText.Text = "STOPPING";

                await _synchronizationService.StopAutoSyncAsync();

                AutoSyncStatusText.Text = "OFF";
                SyncNowButton.IsEnabled = true;
                RefreshDashboardStatus();
            }
            catch (Exception ex)
            {
                AutoSyncStatusText.Text = "ERROR";
                MessageBox.Show(
                    "Automatic synchronization could not be stopped cleanly.\n\n" + LogSanitizer.Sanitize(ex.Message),
                    "Thomas Mart — Auto Sync Error",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
            }
            finally
            {
                AutoSyncToggle.IsEnabled = true;
                SyncNowButton.IsEnabled = true;
            }
        }

        private void SynchronizationService_AutoSyncStatusChanged(string message)
        {
            Dispatcher.BeginInvoke(new Action(() =>
            {
                if (string.IsNullOrWhiteSpace(message))
                {
                    return;
                }

                string safeMessage = LogSanitizer.Sanitize(message, 160);
                AutoSyncStatusText.ToolTip = safeMessage;
                SyncEngineDetailText.Text = safeMessage;

                if (safeMessage.Contains("error", StringComparison.OrdinalIgnoreCase) ||
                    safeMessage.Contains("SAFE RECOVERY", StringComparison.OrdinalIgnoreCase))
                {
                    AutoSyncStatusText.Text = "RECOVERY / ERROR";
                    NextStepText.Text = safeMessage;
                    return;
                }

                if (AutoSyncToggle.IsChecked == true &&
                    _synchronizationService?.IsAutoSyncRunning == true)
                {
                    AutoSyncStatusText.Text = _synchronizationService.ExecutionMode == SyncExecutionMode.DryRun
                        ? "ON (DRY-RUN)"
                        : "ON";
                }
            }));
        }

        private void SynchronizationService_LifecycleStateChanged(SyncLifecycleState state, string message)
        {
            Dispatcher.BeginInvoke(new Action(() =>
            {
                AutoSyncStatusText.Text = state switch
                {
                    SyncLifecycleState.Running => _synchronizationService?.ExecutionMode == SyncExecutionMode.DryRun ? "ON (DRY-RUN)" : "ON",
                    SyncLifecycleState.Starting => "STARTING",
                    SyncLifecycleState.Stopping => "STOPPING",
                    SyncLifecycleState.SafeRecovery => "SAFE RECOVERY",
                    SyncLifecycleState.Faulted => "ERROR",
                    _ => "OFF"
                };

                if (state == SyncLifecycleState.SafeRecovery || state == SyncLifecycleState.Faulted)
                {
                    AutoSyncToggle.IsChecked = false;
                    SyncNowButton.IsEnabled = true;
                }

                RefreshDashboardStatus();
            }));
        }

        private async Task TestFirebaseConnectionAsync()
        {
            if (_firebaseService == null)
            {
                MessageBox.Show(
                    "Firebase is not initialized.\n\n" + _cloudStatusSummary,
                    "Thomas Mart — Firebase",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
                return;
            }

            if (_firebaseService.IsBlockedByBoundary)
            {
                MessageBox.Show(
                    _firebaseService.BoundaryReason,
                    "Thomas Mart — Production Safety Guard",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
                return;
            }

            try
            {
                bool connected = await _firebaseService.TestConnectionAsync();
                _cloudConnected = connected;
                RefreshDashboardStatus();

                MessageBox.Show(
                    connected
                        ? $"Firestore connection successful!\n\nProject: {_firebaseService.GetProjectId()}\nStatus: Connected"
                        : $"Firestore connection failed.\n\nProject: {_firebaseService.GetProjectId()}",
                    connected ? "Thomas Mart — Firestore Connected" : "Thomas Mart — Firestore Error",
                    MessageBoxButton.OK,
                    connected ? MessageBoxImage.Information : MessageBoxImage.Error);
            }
            catch (Exception ex)
            {
                _cloudConnected = false;
                RefreshDashboardStatus();
                MessageBox.Show(
                    "Unexpected Firestore error.\n\n" + LogSanitizer.Sanitize(ex.Message),
                    "Thomas Mart — Firebase Error",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
            }
        }

        private void TestDatabaseConnection()
        {
            try
            {
                bool connected = _databaseService.TestConnection(out string message);
                _sqlConnected = connected;

                if (connected)
                {
                    int productCount = _databaseService.GetProductCount();
                    _sqlStatusSummary = $"Checked {DateTime.Now:HH:mm:ss} ({productCount:N0} rows)";
                    RefreshDashboardStatus();

                    MessageBox.Show(
                        message + "\n\nProduct Table: dbo.Product\nProducts: " + productCount.ToString("N0"),
                        "Thomas Mart — Database Connected",
                        MessageBoxButton.OK,
                        MessageBoxImage.Information);
                }
                else
                {
                    _sqlStatusSummary = "Disconnected (" + DateTime.Now.ToString("HH:mm:ss") + ")";
                    RefreshDashboardStatus();
                    MessageBox.Show(
                        message,
                        "Thomas Mart — SQL Server Error",
                        MessageBoxButton.OK,
                        MessageBoxImage.Error);
                }
            }
            catch (Exception ex)
            {
                _sqlConnected = false;
                _sqlStatusSummary = "SQL check error";
                RefreshDashboardStatus();

                MessageBox.Show(
                    "Unexpected error while testing SQL Server.\n\n" + LogSanitizer.Sanitize(ex.Message),
                    "Thomas Mart — Error",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
            }
        }

        protected override async void OnClosing(CancelEventArgs e)
        {
            if (!_closingShutdownCompleted && _synchronizationService != null && _synchronizationService.IsAutoSyncRunning)
            {
                e.Cancel = true;

                try
                {
                    using var timeoutCts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                    await _synchronizationService.StopAutoSyncAsync(timeoutCts.Token);
                }
                catch
                {
                }
                finally
                {
                    _closingShutdownCompleted = true;
                    Close();
                }

                return;
            }

            base.OnClosing(e);
        }

        protected override void OnClosed(EventArgs e)
        {
            if (_synchronizationService != null)
            {
                _synchronizationService.AutoSyncStatusChanged -=
                    SynchronizationService_AutoSyncStatusChanged;
                _synchronizationService.LifecycleStateChanged -=
                    SynchronizationService_LifecycleStateChanged;
            }

            _instanceGuard.Dispose();
            base.OnClosed(e);
        }
    }
}

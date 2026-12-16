using Tommart.Sync.Core.Models;

namespace Tommart.Sync.Core.Services
{
    public enum SyncEnvironmentKind
    {
        IsolatedMock = 0,
        LocalEmulator = 1,
        IsolatedStaging = 2,
        ProductionLocked = 3
    }

    public sealed class BoundaryValidationResult
    {
        public bool IsAllowed { get; init; }
        public SyncEnvironmentKind DetectedEnvironment { get; init; }
        public string Reason { get; init; } = "";

        public static BoundaryValidationResult Allow(SyncEnvironmentKind env, string reason) =>
            new BoundaryValidationResult { IsAllowed = true, DetectedEnvironment = env, Reason = reason };

        public static BoundaryValidationResult Block(SyncEnvironmentKind env, string reason) =>
            new BoundaryValidationResult { IsAllowed = false, DetectedEnvironment = env, Reason = reason };
    }

    public static class ExecutionBoundaryGuard
    {
        public const string ProductionFirebaseProjectId = "jose-fdb42";
        public const string EmulatorFirebaseProjectId = "demo-tommart-dev";
        public const string ProductionSqlDatabaseName = "THOMAS_TRADERS";

        public static BoundaryValidationResult ValidateFirestoreTarget(
            SyncExecutionOptions options,
            string? projectId,
            string? firestoreEmulatorHost)
        {
            ArgumentNullException.ThrowIfNull(options);

            if (options.Mode == SyncExecutionMode.FutureProduction && !options.AllowFutureProduction)
            {
                return BoundaryValidationResult.Block(
                    SyncEnvironmentKind.ProductionLocked,
                    "FutureProduction mode is locked in Phase 8C.2A.");
            }

            bool hasEmulatorHost = !string.IsNullOrWhiteSpace(firestoreEmulatorHost);
            string normalizedProject = (projectId ?? "").Trim();

            if (string.IsNullOrWhiteSpace(normalizedProject))
            {
                return BoundaryValidationResult.Block(
                    SyncEnvironmentKind.ProductionLocked,
                    "Firebase project_id is missing.");
            }

            if (string.Equals(normalizedProject, ProductionFirebaseProjectId, StringComparison.OrdinalIgnoreCase) &&
                !hasEmulatorHost)
            {
                return BoundaryValidationResult.Block(
                    SyncEnvironmentKind.ProductionLocked,
                    $"Production Firebase project '{ProductionFirebaseProjectId}' is blocked in {options.Mode} mode without local emulator isolation.");
            }

            if (hasEmulatorHost)
            {
                if (!string.Equals(normalizedProject, EmulatorFirebaseProjectId, StringComparison.OrdinalIgnoreCase))
                {
                    return BoundaryValidationResult.Block(
                        SyncEnvironmentKind.ProductionLocked,
                        $"Emulator target must use isolated project '{EmulatorFirebaseProjectId}', not '{normalizedProject}'.");
                }

                return BoundaryValidationResult.Allow(
                    SyncEnvironmentKind.LocalEmulator,
                    $"Isolated Firebase emulator target '{EmulatorFirebaseProjectId}' verified.");
            }

            return BoundaryValidationResult.Allow(
                SyncEnvironmentKind.IsolatedStaging,
                $"Isolated non-production Firebase project '{normalizedProject}' verified.");
        }

        public static BoundaryValidationResult ValidateSqlTarget(
            SyncExecutionOptions options,
            string? databaseName,
            bool allowAuthorizedReadOnlyLiveDryRun = false)
        {
            ArgumentNullException.ThrowIfNull(options);

            if (options.Mode == SyncExecutionMode.FutureProduction && !options.AllowFutureProduction)
            {
                return BoundaryValidationResult.Block(
                    SyncEnvironmentKind.ProductionLocked,
                    "FutureProduction SQL mode is locked in Phase 8C.2A.");
            }

            string normalizedDb = (databaseName ?? "").Trim();
            if (string.IsNullOrWhiteSpace(normalizedDb))
            {
                return BoundaryValidationResult.Block(
                    SyncEnvironmentKind.ProductionLocked,
                    "SQL database name is empty.");
            }

            bool isProductionDbName = string.Equals(
                normalizedDb,
                ProductionSqlDatabaseName,
                StringComparison.OrdinalIgnoreCase);

            if (isProductionDbName)
            {
                if (options.Mode == SyncExecutionMode.DryRun && allowAuthorizedReadOnlyLiveDryRun)
                {
                    return BoundaryValidationResult.Allow(
                        SyncEnvironmentKind.IsolatedStaging,
                        "Authorized read-only DryRun enabled for isolated verification.");
                }

                return BoundaryValidationResult.Block(
                    SyncEnvironmentKind.ProductionLocked,
                    $"Live store database '{ProductionSqlDatabaseName}' is blocked in {options.Mode} mode. Use an isolated/synthetic test database (e.g., THOMAS_TRADERS_TEST).");
            }

            return BoundaryValidationResult.Allow(
                SyncEnvironmentKind.IsolatedStaging,
                $"Isolated SQL database '{normalizedDb}' verified.");
        }
    }
}

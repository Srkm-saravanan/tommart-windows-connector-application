using FirebaseAdmin;
using Google.Apis.Auth.OAuth2;
using Google.Cloud.Firestore;
using System;
using System.IO;
using System.Text.Json;
using System.Threading.Tasks;
using Tommart.Sync.Core.Models;
using Tommart.Sync.Core.Services;

namespace Tommart_windows.Firebase
{
    public class FirebaseService
    {
        private readonly FirestoreDb? _firestoreDb;
        private readonly string _projectId;

        public bool IsBlockedByBoundary { get; }
        public string BoundaryReason { get; } = "";
        public SyncEnvironmentKind DetectedEnvironment { get; }

        public FirebaseService() : this(new SyncExecutionOptions { Mode = SyncExecutionMode.DryRun })
        {
        }

        public FirebaseService(SyncExecutionOptions options)
        {
            ArgumentNullException.ThrowIfNull(options);

            string? emulatorHost = Environment.GetEnvironmentVariable("FIRESTORE_EMULATOR_HOST");
            string serviceAccountPath = Path.Combine(
                AppContext.BaseDirectory,
                "Firebase",
                "serviceAccount.json");

            if (!string.IsNullOrWhiteSpace(emulatorHost))
            {
                _projectId = Environment.GetEnvironmentVariable("GCLOUD_PROJECT")
                             ?? ExecutionBoundaryGuard.EmulatorFirebaseProjectId;
            }
            else
            {
                if (!File.Exists(serviceAccountPath))
                {
                    throw new FileNotFoundException(
                        "Firebase service account file was not found.",
                        serviceAccountPath);
                }

                string json = File.ReadAllText(serviceAccountPath);
                using JsonDocument document = JsonDocument.Parse(json);

                if (!document.RootElement.TryGetProperty("project_id", out JsonElement projectIdElement))
                {
                    throw new Exception("The serviceAccount.json file does not contain a project_id.");
                }

                _projectId = projectIdElement.GetString() ?? "";
            }

            if (string.IsNullOrWhiteSpace(_projectId))
            {
                throw new Exception("Firebase Project ID is empty.");
            }

            // Enforce execution boundary BEFORE constructing FirestoreDb or FirebaseApp!
            BoundaryValidationResult boundary =
                ExecutionBoundaryGuard.ValidateFirestoreTarget(options, _projectId, emulatorHost);

            DetectedEnvironment = boundary.DetectedEnvironment;
            BoundaryReason = boundary.Reason;

            if (!boundary.IsAllowed)
            {
                IsBlockedByBoundary = true;
                _firestoreDb = null;
                return;
            }

            if (!string.IsNullOrWhiteSpace(emulatorHost))
            {
                _firestoreDb = new FirestoreDbBuilder
                {
                    ProjectId = _projectId,
                    EmulatorDetection = Google.Api.Gax.EmulatorDetection.EmulatorOnly
                }.Build();
                return;
            }

#pragma warning disable CS0618
            GoogleCredential credential = GoogleCredential.FromFile(serviceAccountPath);
#pragma warning restore CS0618

            if (FirebaseApp.DefaultInstance == null)
            {
                FirebaseApp.Create(new AppOptions
                {
                    Credential = credential,
                    ProjectId = _projectId
                });
            }

            _firestoreDb = new FirestoreDbBuilder
            {
                ProjectId = _projectId,
                Credential = credential
            }.Build();
        }

        public FirestoreDb? GetFirestore()
        {
            return _firestoreDb;
        }

        public string GetProjectId()
        {
            return _projectId;
        }

        public async Task<bool> TestConnectionAsync()
        {
            if (_firestoreDb == null || IsBlockedByBoundary)
            {
                return false;
            }

            try
            {
                CollectionReference config = _firestoreDb.Collection("config");
                await config.Limit(1).GetSnapshotAsync().ConfigureAwait(false);
                return true;
            }
            catch
            {
                return false;
            }
        }
    }
}

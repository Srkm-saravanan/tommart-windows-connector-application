using FirebaseAdmin;
using Google.Apis.Auth.OAuth2;
using Google.Cloud.Firestore;
using System;
using System.IO;
using System.Text.Json;
using System.Threading.Tasks;

namespace Tommart_windows.Firebase
{
    public class FirebaseService
    {
        private readonly FirestoreDb _firestoreDb;

        private readonly string _projectId;


        // =====================================================
        // CONSTRUCTOR
        // =====================================================

        public FirebaseService()
        {
            string serviceAccountPath =
                Path.Combine(
                    AppContext.BaseDirectory,
                    "Firebase",
                    "serviceAccount.json");


            if (!File.Exists(serviceAccountPath))
            {
                throw new FileNotFoundException(
                    "Firebase service account file was not found.",
                    serviceAccountPath);
            }


            string json =
                File.ReadAllText(
                    serviceAccountPath);


            using JsonDocument document =
                JsonDocument.Parse(json);


            if (!document.RootElement.TryGetProperty(
                    "project_id",
                    out JsonElement projectIdElement))
            {
                throw new Exception(
                    "The serviceAccount.json file does not contain a project_id.");
            }


            _projectId =
                projectIdElement.GetString() ?? "";


            if (string.IsNullOrWhiteSpace(
                    _projectId))
            {
                throw new Exception(
                    "Firebase Project ID is empty.");
            }


            // =================================================
            // GOOGLE CREDENTIAL
            // =================================================

#pragma warning disable CS0618

            GoogleCredential credential =
                GoogleCredential.FromFile(
                    serviceAccountPath);

#pragma warning restore CS0618


            // =================================================
            // FIREBASE ADMIN
            // =================================================

            if (FirebaseApp.DefaultInstance == null)
            {
                FirebaseApp.Create(
                    new AppOptions
                    {
                        Credential = credential,
                        ProjectId = _projectId
                    });
            }


            // =================================================
            // FIRESTORE
            // =================================================

            _firestoreDb =
                new FirestoreDbBuilder
                {
                    ProjectId = _projectId,
                    Credential = credential
                }
                .Build();
        }


        // =====================================================
        // GET FIRESTORE
        // =====================================================

        public FirestoreDb GetFirestore()
        {
            return _firestoreDb;
        }


        // =====================================================
        // GET PROJECT ID
        // =====================================================

        public string GetProjectId()
        {
            return _projectId;
        }


        // =====================================================
        // TEST FIRESTORE CONNECTION
        // =====================================================

        public async Task<bool> TestConnectionAsync()
        {
            try
            {
                CollectionReference config =
                    _firestoreDb.Collection(
                        "config");


                await config
                    .Limit(1)
                    .GetSnapshotAsync();


                return true;
            }
            catch
            {
                return false;
            }
        }
    }
}
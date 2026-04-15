using FirebaseAdmin;
using FirebaseAdmin.Messaging;
using Google.Apis.Auth.OAuth2;
using Microsoft.Extensions.Configuration;

namespace YousefZuaianatAPI.Services
{
    public class FirebaseService
    {
        private readonly IConfiguration _configuration;

        public FirebaseService(IConfiguration configuration, IHostEnvironment env)
        {
            _configuration = configuration;

            if (FirebaseApp.DefaultInstance == null)
            {
                // TODO: Replace with actual path or configuration
                // User should place "firebase-admin.json" in the root or provide path in appsettings.
                var credentialPath = Path.Combine(env.ContentRootPath, "firebase-admin.json");

                if (File.Exists(credentialPath))
                {
                    FirebaseApp.Create(new AppOptions()
                    {
                        Credential = GoogleCredential.FromFile(credentialPath)
                    });
                }
                else
                {
                    // Fallback or Log warning
                    // For now, we allow app to start but notification might fail if not configured
                    Console.WriteLine("WARNING: firebase-admin.json not found. Notifications will fail.");
                }
            }
        }

        public async Task SendNotification(string videoToken, string title, string body, string? data = null)
        {
            if (FirebaseApp.DefaultInstance == null) return;

            var dataDict = new Dictionary<string, string>()
            {
                { "type", "notification" },
                { "click_action", "FLUTTER_NOTIFICATION_CLICK" }
            };

            if (data != null)
            {
                dataDict.Add("payload", data);
            }

            var message = new Message()
            {
                Token = videoToken,
                Notification = new Notification()
                {
                    Title = title,
                    Body = body
                },
                Data = dataDict
            };

            try
            {
                string response = await FirebaseMessaging.DefaultInstance.SendAsync(message);
                Console.WriteLine("Successfully sent message: " + response);
            }
            catch (Exception ex)
            {
                Console.WriteLine("Error sending message: " + ex.Message);
            }
        }
    }
}

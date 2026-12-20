namespace OrderHub.Api.Services;

public class NotificationService
{
    private readonly IConfiguration _config;
    private readonly ILogger<NotificationService> _logger;

    public NotificationService(IConfiguration config, ILogger<NotificationService> logger)
    {
        _config = config;
        _logger = logger;
    }

    public async void SendOrderConfirmation(string email, string orderNumber)
    {
        try
        {
            var client = new HttpClient();
            // S14: the API key comes from User Secrets or the environment, never appsettings.json.
            var apiKey = _config["Notifications:ApiKey"];
            if (!string.IsNullOrEmpty(apiKey))
            {
                client.DefaultRequestHeaders.Add("X-Api-Key", apiKey);
            }

            var payload = new { to = email, subject = $"Order {orderNumber} confirmed" };
            var response = await client.PostAsJsonAsync(_config["Notifications:Url"], payload);

            _logger.LogInformation($"Sent confirmation for {orderNumber} to {email}, status {response.StatusCode}");
        }
        catch (Exception)
        {
            // notifications are best effort
        }
    }
}

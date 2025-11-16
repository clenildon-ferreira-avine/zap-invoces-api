
using System.Text;
using System.Text.Json;
using zap_invoice_api.Domain.Models;
using Microsoft.Extensions.Logging;

namespace zap_invoice_api.Data.Services
{
	public class N8nWebhookService
	{
		private readonly HttpClient _httpClient;
		private readonly ILogger<N8nWebhookService> _logger;
		private readonly string _webhookPath;

		public N8nWebhookService(HttpClient httpClient, ILogger<N8nWebhookService> logger, IConfiguration configuration)
		{
			_httpClient = httpClient;
			_logger = logger;
			_webhookPath = configuration.GetSection("N8n").GetValue<string>("WebhookPath") ?? "/webhook-test/teste";
		}

		public async Task SendOrderAsync(Order order)
		{
			await SendOrdersAsync(new List<Order> { order });
		}

		public async Task SendOrdersAsync(List<Order> orders)
		{
			var json = JsonSerializer.Serialize(orders);
			var content = new StringContent(json, Encoding.UTF8, "application/json");
			const int maxRetries = 3;
			int attempt = 0;
			_logger.LogInformation("Enviando lista de pedidos para o n8n: {OrderJson}", json);
			while (true)
			{
				try
				{
					var requestUri = _webhookPath.StartsWith("/") ? _webhookPath : "/" + _webhookPath;
					var response = await _httpClient.PostAsync(requestUri, content);
					var responseBody = await response.Content.ReadAsStringAsync();
					_logger.LogInformation("Resposta do n8n: StatusCode={StatusCode}, Body={Body}", response.StatusCode, responseBody);
					response.EnsureSuccessStatusCode();
					break;
				}
				catch (Exception ex) when (attempt < maxRetries - 1)
				{
					attempt++;
					_logger.LogWarning(ex, "Tentativa {Attempt} falhou ao enviar lista de pedidos para o n8n. Retentando...", attempt);
					await Task.Delay(1000 * attempt);
				}
				catch (Exception ex)
				{
					_logger.LogError(ex, "Erro ao enviar lista de pedidos para o n8n após {MaxRetries} tentativas.", maxRetries);
					throw;
				}
			}
		}
	}
}
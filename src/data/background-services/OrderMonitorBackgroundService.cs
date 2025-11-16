using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace zap_invoice_api.Data.BackgroundServices
{
	public class OrderMonitorBackgroundService : BackgroundService
	{
		private readonly IServiceProvider _serviceProvider;
		private readonly ILogger<OrderMonitorBackgroundService> _logger;
	private readonly TimeSpan _interval = TimeSpan.FromMinutes(30);

		public OrderMonitorBackgroundService(IServiceProvider serviceProvider, ILogger<OrderMonitorBackgroundService> logger)
		{
			_serviceProvider = serviceProvider;
			_logger = logger;
		}

		protected override async Task ExecuteAsync(CancellationToken stoppingToken)
		{
			while (!stoppingToken.IsCancellationRequested)
			{
				try
				{
					using (var scope = _serviceProvider.CreateScope())
					{
						var handler = scope.ServiceProvider.GetRequiredService<zap_invoice_api.Features.OrderMonitor.OrderMonitorHandler>();
						var response = await handler.HandleAsync();
						if (response.Sent.Count > 0)
							_logger.LogInformation($"{response.Sent.Count} order(s) sent to n8n at {DateTime.Now}");
					}
				}
				catch (Exception ex)
				{
					_logger.LogError(ex, "Error in OrderMonitorBackgroundService");
				}
				await Task.Delay(_interval, stoppingToken);
			}
		}
	}
}
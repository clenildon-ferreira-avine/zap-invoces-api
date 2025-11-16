using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using MySqlConnector;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using zap_invoice_api.Data.Services;
using zap_invoice_api.Domain.Models;

namespace zap_invoice_api.Features.OrderMonitor
{
	public class OrderMonitorHandler
	{
		private readonly N8nWebhookService _n8nWebhookService;
		private readonly string _connectionString;
		private readonly ILogger<OrderMonitorHandler> _logger;
		private readonly OutboundMessageQueue _outboundQueue;

		public OrderMonitorHandler(N8nWebhookService n8nWebhookService, IConfiguration configuration, ILogger<OrderMonitorHandler> logger, OutboundMessageQueue outboundQueue)
		{
			_n8nWebhookService = n8nWebhookService;
			_connectionString = configuration.GetConnectionString("DefaultConnection")
				?? throw new InvalidOperationException("Database connection string not found.");
			_logger = logger;
			_outboundQueue = outboundQueue;
		}

		public async Task<OrderMonitorResponse> HandleAsync(OrderMonitorRequest? request = null)
		{
			var orders = new List<Order>();
			using var connection = new MySqlConnection(_connectionString);
			await connection.OpenAsync();

			var sql = @"SELECT id, nr_pedido, cod_fornec, dsc_forn, it_codigo, dsc_item, nr_solic, dt_entrega, usuario, nr_celular, status FROM pedido WHERE 1=1";
			var parameters = new List<MySqlParameter>();

			if (request?.Status != null)
			{
				sql += " AND status = @status";
				parameters.Add(new MySqlParameter("@status", request.Status));
			}
			else
			{
				sql += " AND status <> @excluded";
				parameters.Add(new MySqlParameter("@excluded", "E"));
			}

			if (request?.OrderNumber != null)
			{
				sql += " AND nr_pedido = @nr_pedido";
				parameters.Add(new MySqlParameter("@nr_pedido", request.OrderNumber));
			}

			if (request?.FromDeliveryDate != null)
			{
				sql += " AND dt_entrega >= @fromDate";
				parameters.Add(new MySqlParameter("@fromDate", request.FromDeliveryDate));
			}

			sql += " ORDER BY dt_entrega ASC";

			if (request?.Limit != null && request.Limit > 0)
			{
				sql += " LIMIT @limit";
				parameters.Add(new MySqlParameter("@limit", request.Limit));
			}

			using var command = new MySqlCommand(sql, connection);
			if (parameters.Any())
				command.Parameters.AddRange(parameters.ToArray());

			using var reader = await command.ExecuteReaderAsync();
			while (await reader.ReadAsync())
			{
				orders.Add(new Order
				{
					Id = reader.GetInt32("id"),
					OrderNumber = reader.GetInt32("nr_pedido"),
					SupplierCode = reader.GetInt32("cod_fornec"),
					SupplierDescription = reader["dsc_forn"] as string,
					ItemCode = reader["it_codigo"] as string,
					ItemDescription = reader["dsc_item"] as string,
					RequesterNumber = reader.GetInt32("nr_solic"),
					DeliveryDate = reader.GetDateTime("dt_entrega"),
					User = reader["usuario"] as string,
					PhoneNumber = reader["nr_celular"] as string,
					Status = reader["status"] as string
				});
			}

			string NormalizePhone(string? s)
			{
				if (string.IsNullOrWhiteSpace(s)) return string.Empty;
				return new string((s ?? string.Empty).Where(char.IsDigit).ToArray());
			}

			var compositeGroups = orders.GroupBy(o => new { o.OrderNumber, Requester = o.RequesterNumber, Phone = NormalizePhone(o.PhoneNumber) });
			var tasks = new List<Task>();

			foreach (var comp in compositeGroups)
			{
				var key = comp.Key;
				if (string.IsNullOrEmpty(key.Phone))
				{
					_logger.LogWarning("Ignorando grupo nr_pedido={OrderNumber} nr_solic={Requester} por telefone vazio.", key.OrderNumber, key.Requester);
					continue;
				}

				var pList = comp.Where(x => (x.Status ?? string.Empty).ToUpperInvariant() == "P").ToList();
				if (pList.Any())
				{
					_logger.LogInformation("Enfileirando grupo P: nr_pedido={OrderNumber}, nr_solic={Requester}, telefone={Phone}, itens={Count}", key.OrderNumber, key.Requester, key.Phone, pList.Count);
					tasks.Add(_outboundQueue.EnqueueAsync(pList).AsTask());
				}

				var aList = comp.Where(x => (x.Status ?? string.Empty).ToUpperInvariant() == "A").ToList();
				if (aList.Any())
				{
					_logger.LogInformation("Enfileirando grupo A: nr_pedido={OrderNumber}, nr_solic={Requester}, telefone={Phone}, itens={Count}", key.OrderNumber, key.Requester, key.Phone, aList.Count);
					tasks.Add(_outboundQueue.EnqueueAsync(aList).AsTask());
				}

				var others = comp.Where(x => {
					var s = (x.Status ?? string.Empty).ToUpperInvariant();
					return s != "P" && s != "A";
				}).ToList();
				if (others.Any())
				{
					var byComposite = others.GroupBy(o => new { Status = (o.Status ?? string.Empty).ToUpperInvariant(), User = o.User ?? string.Empty, Phone = key.Phone });
					foreach (var cg in byComposite)
					{
						var list = cg.ToList();
						_logger.LogInformation("Enfileirando grupo OTHER: nr_pedido={OrderNumber}, status={Status}, usuario={User}, telefone={Phone}, itens={Count}", key.OrderNumber, cg.Key.Status, cg.Key.User, cg.Key.Phone, list.Count);
						tasks.Add(_outboundQueue.EnqueueAsync(list).AsTask());
					}
				}
			}

			await Task.WhenAll(tasks);
			return new OrderMonitorResponse { Sent = orders };
		}
	}
}
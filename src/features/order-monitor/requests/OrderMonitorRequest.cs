using System;

namespace zap_invoice_api.Features.OrderMonitor
{
	public class OrderMonitorRequest
	{
		public int? OrderNumber { get; set; }

		public DateTime? FromDeliveryDate { get; set; }

	// Se null, o handler enviará todos os pedidos com status diferente de 'E'
	public string? Status { get; set; } = null;
		public int? Limit { get; set; }
	}
}
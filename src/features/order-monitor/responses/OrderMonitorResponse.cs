using zap_invoice_api.Domain.Models;
using System.Collections.Generic;

namespace zap_invoice_api.Features.OrderMonitor
{
	public class OrderMonitorResponse
	{
		public List<Order> Sent { get; set; } = new();
	}
}
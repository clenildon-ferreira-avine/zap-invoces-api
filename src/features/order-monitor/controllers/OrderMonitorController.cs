using Microsoft.AspNetCore.Mvc;
using zap_invoice_api.Features.OrderMonitor;

namespace zap_invoice_api.Features.OrderMonitor.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class OrderMonitorController : ControllerBase
    {
        private readonly OrderMonitorHandler _handler;

        public OrderMonitorController(OrderMonitorHandler handler)
        {
            _handler = handler;
        }

        [HttpPost("run")]
        public async Task<IActionResult> Run([FromBody] OrderMonitorRequest? request)
        {
            var response = await _handler.HandleAsync(request);
            return Ok(response);
        }
    }
}
var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers();
builder.Services.AddHealthChecks();
var n8nConfig = builder.Configuration.GetSection("N8n");
builder.Services.AddHttpClient<zap_invoice_api.Data.Services.N8nWebhookService>(client =>
{
	var baseUrl = n8nConfig.GetValue<string>("BaseUrl");
	if (!string.IsNullOrWhiteSpace(baseUrl))
		client.BaseAddress = new Uri(baseUrl);
});

builder.Services.AddSingleton<zap_invoice_api.Data.Services.OutboundMessageQueue>();
builder.Services.AddHostedService<zap_invoice_api.Data.Services.OutboundQueueProcessor>();

builder.Services.AddScoped<zap_invoice_api.Features.OrderMonitor.OrderMonitorHandler>();
builder.Services.AddHostedService<zap_invoice_api.Data.BackgroundServices.OrderMonitorBackgroundService>();

var app = builder.Build();
app.UseAuthorization();
app.MapHealthChecks("/health");
app.MapControllers();
app.Run();
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using System.Threading.Tasks;
using System.Threading;
using zap_invoice_api.Domain.Models;

namespace zap_invoice_api.Data.Services
{
    public class OutboundQueueProcessor : BackgroundService
    {
        private readonly OutboundMessageQueue _queue;
        private readonly N8nWebhookService _n8nWebhookService;
        private readonly ILogger<OutboundQueueProcessor> _logger;
        private readonly int _maxAttempts = 5;
        private readonly TimeSpan _baseDelay = TimeSpan.FromSeconds(5);

        public OutboundQueueProcessor(OutboundMessageQueue queue, N8nWebhookService n8nWebhookService, ILogger<OutboundQueueProcessor> logger)
        {
            _queue = queue;
            _n8nWebhookService = n8nWebhookService;
            _logger = logger;
        }

        public override async Task StartAsync(CancellationToken cancellationToken)
        {
            try
            {
                foreach (var f in _queue.ScanPendingFiles())
                {
                    await _queue.EnqueuePathAsync(f, cancellationToken);
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Erro ao escanear arquivos pendentes no startup da fila outbound");
            }

            await base.StartAsync(cancellationToken);
            return;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            await foreach (var path in _queue.Reader.ReadAllAsync(stoppingToken))
            {
                try
                {
                    if (string.IsNullOrEmpty(path) || !File.Exists(path))
                    {
                        _logger.LogWarning("Caminho inválido na fila outbound: {Path}", path);
                        continue;
                    }

                    var processingFolder = Path.Combine(AppContext.BaseDirectory, "outbound_queue", "processing");
                    Directory.CreateDirectory(processingFolder);
                    var fileName = Path.GetFileName(path);
                    var processingPath = Path.Combine(processingFolder, fileName);
                    File.Move(path, processingPath, overwrite: true);

                    var persisted = _queue.ReadPersisted(processingPath);
                    if (persisted == null || persisted.Orders == null)
                    {
                        _logger.LogWarning("Mensagem persistida inválida ou corrompida: {Path}", processingPath);
                        File.Delete(processingPath);
                        continue;
                    }

                    _logger.LogInformation("Processando arquivo de fila outbound: {Path} (attempts={Attempts})", processingPath, persisted.Attempts);

                    bool success = false;
                    Exception? lastEx = null;
                    while (persisted.Attempts < _maxAttempts && !success)
                    {
                        try
                        {
                            await _n8nWebhookService.SendOrdersAsync(persisted.Orders);
                            success = true;
                        }
                        catch (Exception ex)
                        {
                            persisted.Attempts++;
                            lastEx = ex;
                            _logger.LogWarning(ex, "Tentativa {Attempt} falhou para {Path}", persisted.Attempts, processingPath);
                            File.WriteAllText(processingPath, System.Text.Json.JsonSerializer.Serialize(persisted, new System.Text.Json.JsonSerializerOptions { PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase }));
                            var delay = TimeSpan.FromMilliseconds(_baseDelay.TotalMilliseconds * Math.Pow(2, persisted.Attempts - 1));
                            await Task.Delay(delay, stoppingToken);
                        }
                    }

                    if (success)
                    {
                        _logger.LogInformation("Processado com sucesso {Path}", processingPath);
                        File.Delete(processingPath);
                    
                        await Task.Delay(TimeSpan.FromSeconds(10), stoppingToken);
                    }
                    else
                    {
                        _logger.LogError(lastEx, "Falhou apos {MaxAttempts} tentativas para {Path}. Movendo para deadletter.", _maxAttempts, processingPath);
                        var deadFolder = Path.Combine(AppContext.BaseDirectory, "outbound_queue", "deadletter");
                        Directory.CreateDirectory(deadFolder);
                        var deadPath = Path.Combine(deadFolder, fileName);
                        File.Move(processingPath, deadPath, overwrite: true);

                        await Task.Delay(TimeSpan.FromSeconds(10), stoppingToken);
                    }
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Erro não tratado ao processar item da fila outbound");
                }
            }
        }
    }
}
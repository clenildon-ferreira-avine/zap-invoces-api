using System.Threading.Channels;
using zap_invoice_api.Domain.Models;
using System.Text.Json;
using System.IO;
using System.Threading;
using System;
using System.Collections.Generic;

namespace zap_invoice_api.Data.Services
{
    public class OutboundMessageQueue
    {
        private readonly Channel<string> _channel;
        private readonly string _basePath;
        private readonly JsonSerializerOptions _jsonOptions = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

        public OutboundMessageQueue()
        {
            _channel = Channel.CreateUnbounded<string>(new UnboundedChannelOptions
            {
                SingleReader = true,
                SingleWriter = false
            });

            _basePath = Path.Combine(AppContext.BaseDirectory, "outbound_queue");
            Directory.CreateDirectory(GetPendingFolder());
            Directory.CreateDirectory(GetProcessingFolder());
            Directory.CreateDirectory(GetDeadLetterFolder());
        }

        private string GetPendingFolder() => Path.Combine(_basePath, "pending");
        private string GetProcessingFolder() => Path.Combine(_basePath, "processing");
        private string GetDeadLetterFolder() => Path.Combine(_basePath, "deadletter");

        private string CreateFileForMessage(PersistedMessage msg)
        {
            var fileName = $"{DateTime.UtcNow:yyyyMMddHHmmss}_{Guid.NewGuid()}.json";
            var path = Path.Combine(GetPendingFolder(), fileName);
            var json = JsonSerializer.Serialize(msg, _jsonOptions);
            File.WriteAllText(path, json);
            return path;
        }

        public ValueTask EnqueueAsync(List<Order> orders, CancellationToken cancellationToken = default)
        {
            if (orders == null) throw new ArgumentNullException(nameof(orders));

            var msg = new PersistedMessage { Orders = orders, Attempts = 0 };
            var path = CreateFileForMessage(msg);

            return _channel.Writer.WriteAsync(path, cancellationToken);
        }

        public ChannelReader<string> Reader => _channel.Reader;

        public IEnumerable<string> ScanPendingFiles()
        {
            var pending = GetPendingFolder();
            if (!Directory.Exists(pending)) yield break;
            foreach (var f in Directory.GetFiles(pending, "*.json"))
                yield return f;
        }

        public PersistedMessage? ReadPersisted(string path)
        {
            if (!File.Exists(path)) return null;
            var json = File.ReadAllText(path);
            try
            {
                return JsonSerializer.Deserialize<PersistedMessage>(json, _jsonOptions);
            }
            catch
            {
                return null;
            }
        }

        public ValueTask EnqueuePathAsync(string path, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrEmpty(path)) throw new ArgumentNullException(nameof(path));
            return _channel.Writer.WriteAsync(path, cancellationToken);
        }

        public class PersistedMessage
        {
            public List<Order>? Orders { get; set; }
            public int Attempts { get; set; }
        }
    }
}
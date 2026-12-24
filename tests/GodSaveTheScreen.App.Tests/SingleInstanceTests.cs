#pragma warning disable xUnit1051 // Die Tests brauchen keine Abbruchbarkeit
using System.IO.Pipes;
using CommunityToolkit.Mvvm.Messaging;
using GodSaveTheScreen.App.Hosting;
using Microsoft.Extensions.Logging;

namespace GodSaveTheScreen.App.Tests;

public sealed class SingleInstanceTests
{
    private sealed class CountingLogger : ILogger
    {
        private int _warnings;
        private int _entries;

        public int Warnings => _warnings;

        public int Entries => _entries;

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            Interlocked.Increment(ref _entries);
            if (logLevel >= LogLevel.Warning)
            {
                Interlocked.Increment(ref _warnings);
            }
        }
    }

    [Fact]
    public async Task BelegtePipe_WartetUndProtokolliertNurEinmalAlsWarnung()
    {
        using var service = new SingleInstanceService("test-" + Guid.NewGuid().ToString("N"));
        using var blocker = new NamedPipeServerStream(service.PipeName, PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
        var logger = new CountingLogger();

        service.StartServer(logger);
        await Task.Delay(1200);

        logger.Warnings.ShouldBe(1);
        // 0 ms, 250 ms, 750 ms: ohne wachsenden Abstand wären es Tausende.
        logger.Entries.ShouldBeInRange(1, 4);
    }

    [Fact]
    public async Task ZweiterStartInDerSitzung_UebergibtSeineArgumente()
    {
        var id = "test-" + Guid.NewGuid().ToString("N");
        var received = new TaskCompletionSource<string[]>(TaskCreationOptions.RunContinuationsAsynchronously);
        var recipient = new object();
        WeakReferenceMessenger.Default.Register<CommandLineReceivedMessage>(recipient, (_, message) =>
        {
            if (message.Args.Contains(id))
            {
                received.TrySetResult(message.Args);
            }
        });
        using var first = new SingleInstanceService(id);
        first.TryAcquire([]).ShouldBeTrue();
        first.StartServer(new CountingLogger());
        using var second = new SingleInstanceService(id);

        second.TryAcquire([id, "--capture", "rect"]).ShouldBeFalse();

        (await received.Task.WaitAsync(TimeSpan.FromSeconds(5))).ShouldBe([id, "--capture", "rect"]);
        GC.KeepAlive(recipient);
    }
}

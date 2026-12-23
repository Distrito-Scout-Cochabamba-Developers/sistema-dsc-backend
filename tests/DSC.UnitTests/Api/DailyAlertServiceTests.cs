using System.Collections.Concurrent;
using System.Threading.Channels;
using DSC.Api;
using DSC.Api.BackgroundJobs;
using DSC.Application;
using DSC.Application.Interfaces;
using DSC.Infrastructure;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace DSC.UnitTests.Api;

public class DailyAlertServiceTests
{
    // 02:00 UTC del 15 de junio = 22:00 del 14 de junio en Bolivia.
    private static readonly DateTimeOffset Start = new(2026, 6, 15, 2, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Service_RunsAtStartupAndThenEveryDayAtSixInBolivia()
    {
        var clock = new ManualClock(Start);
        var rule = new RecordingRule();
        using var host = BuildHost(clock, services => services.AddSingleton<IDailyAlertRule>(rule));
        await host.StartAsync();

        Assert.Equal(TimeSpan.FromHours(8), await clock.NextDelayAsync());
        Assert.Equal([new DateOnly(2026, 6, 14)], rule.Days);

        clock.FireAfter(TimeSpan.FromHours(8));
        Assert.Equal(TimeSpan.FromDays(1), await clock.NextDelayAsync());
        Assert.Equal([new DateOnly(2026, 6, 14), new DateOnly(2026, 6, 15)], rule.Days);

        await host.StopAsync();
    }

    [Fact]
    public async Task Service_KeepsRunningTheOtherRulesAndDaysWhenARuleFails()
    {
        var clock = new ManualClock(Start);
        var rule = new RecordingRule();
        using var host = BuildHost(
            clock,
            services =>
            {
                services.AddSingleton<IDailyAlertRule, FailingRule>();
                services.AddSingleton<IDailyAlertRule>(rule);
            }
        );
        await host.StartAsync();

        var delay = await clock.NextDelayAsync();
        clock.FireAfter(delay);
        await clock.NextDelayAsync();

        Assert.Equal(2, rule.Days.Count);
        await host.StopAsync();
    }

    [Fact]
    public async Task Service_SurvivesARuleThatCannotBeCreated()
    {
        var clock = new ManualClock(Start);
        using var host = BuildHost(
            clock,
            services =>
                services.AddScoped<IDailyAlertRule>(_ => throw new InvalidOperationException())
        );
        await host.StartAsync();

        clock.FireAfter(await clock.NextDelayAsync());

        Assert.Equal(TimeSpan.FromDays(1), await clock.NextDelayAsync());
        await host.StopAsync();
    }

    [Fact]
    public async Task Service_RunsTheHealthyRulesWhenOthersCannotBeCreated()
    {
        var clock = new ManualClock(Start);
        var rule = new RecordingRule();
        using var host = BuildHost(
            clock,
            services =>
            {
                services.AddScoped<IDailyAlertRule, RuleWithMissingDependency>();
                services.AddScoped<IDailyAlertRule>(_ => throw new InvalidOperationException());
                services.AddSingleton<IDailyAlertRule>(rule);
            }
        );
        await host.StartAsync();

        await clock.NextDelayAsync();

        Assert.Equal([new DateOnly(2026, 6, 14)], rule.Days);
        await host.StopAsync();
    }

    [Fact]
    public void Layers_DoNotRegisterTheServiceUnlessAsked()
    {
        var services = new ServiceCollection().AddApplication().AddInfrastructure().AddApi();
        Assert.DoesNotContain(services, x => x.ServiceType == typeof(IHostedService));

        services.AddDailyAlerts();
        Assert.Single(services, x => x.ServiceType == typeof(IHostedService));
    }

    private static IHost BuildHost(TimeProvider clock, Action<IServiceCollection> addRules)
    {
        var builder = Host.CreateEmptyApplicationBuilder(null);
        builder.Logging.ClearProviders();
        builder.Services.AddSingleton(clock);
        builder.Services.AddDailyAlerts();
        addRules(builder.Services);
        return builder.Build();
    }

    private sealed class RecordingRule : IDailyAlertRule
    {
        private readonly ConcurrentQueue<DateOnly> days = new();
        public IReadOnlyCollection<DateOnly> Days => days;

        public Task EvaluateAsync(DateOnly today, CancellationToken cancellationToken)
        {
            days.Enqueue(today);
            return Task.CompletedTask;
        }
    }

    private interface IUnregistered;

    private sealed class RuleWithMissingDependency(IUnregistered dependency) : IDailyAlertRule
    {
        public Task EvaluateAsync(DateOnly today, CancellationToken cancellationToken) =>
            throw new InvalidOperationException(dependency.ToString());
    }

    private sealed class FailingRule : IDailyAlertRule
    {
        public Task EvaluateAsync(DateOnly today, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("Regla rota");
    }

    /// <summary>Reloj cuyas esperas solo terminan cuando la prueba adelanta la hora.</summary>
    private sealed class ManualClock(DateTimeOffset start) : TimeProvider
    {
        private readonly Channel<ManualTimer> timers = Channel.CreateUnbounded<ManualTimer>();
        private DateTimeOffset now = start;
        private ManualTimer? pending;

        public override DateTimeOffset GetUtcNow() => now;

        public override ITimer CreateTimer(
            TimerCallback callback,
            object? state,
            TimeSpan dueTime,
            TimeSpan period
        )
        {
            var timer = new ManualTimer(() => callback(state), dueTime);
            timers.Writer.TryWrite(timer);
            return timer;
        }

        public async Task<TimeSpan> NextDelayAsync()
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
            pending = await timers.Reader.ReadAsync(timeout.Token);
            return pending.DueTime;
        }

        public void FireAfter(TimeSpan elapsed)
        {
            now += elapsed;
            pending!.Fire();
        }
    }

    private sealed class ManualTimer(Action fire, TimeSpan dueTime) : ITimer
    {
        public TimeSpan DueTime => dueTime;

        public void Fire() => fire();

        public bool Change(TimeSpan dueTime, TimeSpan period) => true;

        public void Dispose() { }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}

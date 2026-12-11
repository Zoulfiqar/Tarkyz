using System;
using System.ServiceProcess;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Tarkyz.Watchdog;

/// <summary>
/// A second, independent Windows Service whose only job is to keep TarkyzService running.
/// This is what turns "stop the service in services.msc / taskkill the process" from an
/// instant bypass into, at most, a brief gap before enforcement resumes - the friction
/// Strict Mode relies on. It is NOT, and cannot be, an unkillable lock: an administrator
/// who stops BOTH services (or disables them in services.msc) can still turn enforcement
/// off entirely. That is by design - this runs on the user's own machine, under their own
/// control, and should never try to outrun its own admin.
/// </summary>
public class WatchdogWorker : BackgroundService
{
    private const string MonitoredServiceName = "TarkyzService";
    private static readonly TimeSpan CheckInterval = TimeSpan.FromSeconds(5);

    private readonly ILogger<WatchdogWorker> _logger;

    public WatchdogWorker(ILogger<WatchdogWorker> logger)
    {
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation("Tarkyz watchdog starting, monitoring {Service}.", MonitoredServiceName);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                EnsureMonitoredServiceRunning();
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Could not check/start {Service}.", MonitoredServiceName);
            }

            try
            {
                await Task.Delay(CheckInterval, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }

    private void EnsureMonitoredServiceRunning()
    {
        using var controller = new ServiceController(MonitoredServiceName);

        controller.Refresh();

        if (controller.Status == ServiceControllerStatus.Running) return;

        if (controller.Status is ServiceControllerStatus.Stopped or ServiceControllerStatus.StartPending)
        {
            _logger.LogWarning("{Service} is not running (status: {Status}); starting it.",
                MonitoredServiceName, controller.Status);

            if (controller.Status == ServiceControllerStatus.Stopped)
                controller.Start();
        }
    }
}

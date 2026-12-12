using System.Globalization;
using FingVibe.Core.Models;
using Microsoft.Data.Sqlite;

namespace FingVibe.Core.Storage;

public sealed partial class DeviceInventoryStore
{
    // Local scan-tuning evidence; it never changes inventory, history or scan decisions.
    internal static readonly TimeSpan ScanMeasurementRetention = TimeSpan.FromDays(90);

    private const string MeasurementSchema = """
        CREATE TABLE IF NOT EXISTS scan_measurements (
            scan_id TEXT PRIMARY KEY NOT NULL, subnet TEXT NOT NULL, trigger TEXT NOT NULL,
            saved_at TEXT NOT NULL, saved_ticks INTEGER NOT NULL,
            completed INTEGER NOT NULL CHECK(completed IN (0,1)),
            total_addresses INTEGER NOT NULL CHECK(total_addresses>=0),
            known_addresses INTEGER NOT NULL CHECK(known_addresses>=0),
            quick_ms INTEGER, duration_ms INTEGER NOT NULL CHECK(duration_ms>=0),
            ping_concurrency INTEGER NOT NULL, ping_timeout_ms INTEGER NOT NULL, arp_concurrency INTEGER NOT NULL,
            quick_retry_pause_ms INTEGER NOT NULL, sleep_retry_offsets_ms TEXT NOT NULL);
        CREATE INDEX IF NOT EXISTS scan_measurements_time ON scan_measurements(saved_ticks);
        CREATE TABLE IF NOT EXISTS scan_measurement_steps (
            scan_id TEXT NOT NULL, step TEXT NOT NULL, round INTEGER NOT NULL,
            started_ms INTEGER NOT NULL, ended_ms INTEGER NOT NULL,
            checked INTEGER NOT NULL CHECK(checked>=0), confirmed INTEGER NOT NULL CHECK(confirmed>=0),
            PRIMARY KEY(scan_id, step, round));
        CREATE TABLE IF NOT EXISTS scan_detections (
            scan_id TEXT NOT NULL, address TEXT NOT NULL, method TEXT NOT NULL,
            attempt INTEGER NOT NULL CHECK(attempt>=1), stage TEXT NOT NULL,
            elapsed_ms INTEGER NOT NULL, latency_ms INTEGER,
            PRIMARY KEY(scan_id, address));
        CREATE TABLE IF NOT EXISTS scan_missed_known (
            scan_id TEXT NOT NULL, address TEXT NOT NULL,
            PRIMARY KEY(scan_id, address));
        """;

    // Writes one logical scan's measurements and removes measurements older than the retention period.
    public async Task SaveScanMeasurementsAsync(Guid scanId, string subnet, string trigger, DateTimeOffset savedAt,
        ScanMeasurements measurements, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(measurements);
        if (scanId == Guid.Empty || !ValidSubnet(subnet) || string.IsNullOrWhiteSpace(trigger))
            throw new ArgumentException("Scan measurements need a scan identity, subnet and trigger.");
        await _gate.WaitAsync(cancellationToken);
        try
        {
            if (!File.Exists(_databasePath))
                throw new InvalidOperationException("The SQLite inventory does not exist yet; scan measurements were not saved.");
            await using var fileLock = LockFile();
            using var connection = Open(_databasePath);
            using var transaction = connection.BeginTransaction();
            Execute(connection, transaction, MeasurementSchema);
            var id = scanId.ToString("D");
            foreach (var table in new[] { "scan_measurement_steps", "scan_detections", "scan_missed_known", "scan_measurements" })
                Execute(connection, transaction, $"DELETE FROM {table} WHERE scan_id=$id", ("$id", id));
            var settings = measurements.Settings;
            Execute(connection, transaction, """
                INSERT INTO scan_measurements VALUES($id,$subnet,$trigger,$at,$ticks,$completed,$total,$known,
                    $quick,$duration,$ping,$timeout,$arp,$pause,$offsets)
                """,
                ("$id", id), ("$subnet", subnet), ("$trigger", trigger),
                ("$at", savedAt.ToString("O", CultureInfo.InvariantCulture)), ("$ticks", savedAt.UtcTicks),
                ("$completed", measurements.Completed ? 1 : 0), ("$total", measurements.TotalAddresses),
                ("$known", measurements.KnownAddresses), ("$quick", Milliseconds(measurements.QuickPhaseDuration)),
                ("$duration", Milliseconds(measurements.Duration)), ("$ping", settings.PingConcurrency),
                ("$timeout", settings.PingTimeoutMilliseconds), ("$arp", settings.ArpConcurrency),
                ("$pause", Milliseconds(settings.QuickRetryPause)),
                ("$offsets", string.Join(',', settings.SleepRetryOffsets.Select(offset =>
                    Milliseconds(offset).ToString(CultureInfo.InvariantCulture)))));
            foreach (var step in measurements.Steps)
            {
                cancellationToken.ThrowIfCancellationRequested();
                Execute(connection, transaction,
                    "INSERT INTO scan_measurement_steps VALUES($id,$step,$round,$started,$ended,$checked,$confirmed)",
                    ("$id", id), ("$step", step.Step.ToString()), ("$round", step.Round),
                    ("$started", Milliseconds(step.Started)), ("$ended", Milliseconds(step.Ended)),
                    ("$checked", step.Checked), ("$confirmed", step.Confirmed));
            }
            foreach (var detection in measurements.Detections)
            {
                cancellationToken.ThrowIfCancellationRequested();
                Execute(connection, transaction,
                    "INSERT INTO scan_detections VALUES($id,$address,$method,$attempt,$stage,$elapsed,$latency)",
                    ("$id", id), ("$address", detection.Address.ToString()), ("$method", detection.Method.ToString()),
                    ("$attempt", detection.Attempt), ("$stage", detection.Stage.ToString()),
                    ("$elapsed", Milliseconds(detection.Elapsed)), ("$latency", detection.LatencyMilliseconds));
            }
            foreach (var address in measurements.MissedKnownAddresses.Distinct())
                Execute(connection, transaction, "INSERT INTO scan_missed_known VALUES($id,$address)",
                    ("$id", id), ("$address", address.ToString()));

            var cutoff = (savedAt - ScanMeasurementRetention).UtcTicks;
            foreach (var table in new[] { "scan_measurement_steps", "scan_detections", "scan_missed_known" })
                Execute(connection, transaction,
                    $"DELETE FROM {table} WHERE scan_id IN (SELECT scan_id FROM scan_measurements WHERE saved_ticks<$cutoff)",
                    ("$cutoff", cutoff));
            Execute(connection, transaction, "DELETE FROM scan_measurements WHERE saved_ticks<$cutoff", ("$cutoff", cutoff));
            cancellationToken.ThrowIfCancellationRequested();
            transaction.Commit();
        }
        catch (SqliteException exception) { throw StorageError(exception); }
        finally { _gate.Release(); }
    }

    private static long Milliseconds(TimeSpan value) => (long)Math.Max(0, value.TotalMilliseconds);

    private static long? Milliseconds(TimeSpan? value) => value is { } duration ? Milliseconds(duration) : null;
}

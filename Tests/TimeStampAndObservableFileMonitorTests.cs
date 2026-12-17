using System.Collections.Concurrent;
using System.Reflection;
using NUnit.Framework;

namespace PolyhydraGames.Core.Models.Test;

[TestFixture]
public class TimeStampAndObservableFileMonitorTests
{
    [Test]
    public void Stamp_ConcurrentPairs_CompletesWithoutLeavingAnActiveTimestamp()
    {
        var name = $"concurrent-{Guid.NewGuid():N}";

        Assert.DoesNotThrow(() => RunConcurrently(64, () => TimeStamp.Stamp(name)));

        Assert.That(GetActiveStamps().ContainsKey(name), Is.False);
    }

    // Defines the semantics for concurrent first-use Stamp calls: TimeStamp.Stamp toggles a
    // per-name entry atomically (TryAdd starts it, TryRemove completes it), so pairing is
    // deterministic regardless of thread interleaving - it is NOT lossy. An odd number of
    // concurrent calls on the same name always leaves exactly one active (started, not yet
    // completed) entry; it never leaves the dictionary in a corrupted or ambiguous state.
    [Test]
    public void Stamp_ConcurrentOddCount_DeterministicallyLeavesExactlyOneActiveTimestamp()
    {
        var name = $"concurrent-odd-{Guid.NewGuid():N}";

        Assert.DoesNotThrow(() => RunConcurrently(65, () => TimeStamp.Stamp(name)));

        Assert.That(GetActiveStamps().ContainsKey(name), Is.True,
            "An odd number of concurrent first-use calls must deterministically leave exactly " +
            "one active timestamp - proving the toggle pairing is not lossy under contention.");
    }

    [Test]
    public void Initialize_IsIdempotent_AndDisposeReleasesTheWatcher()
    {
        var folder = Path.Combine(Path.GetTempPath(), $"core-models-monitor-{Guid.NewGuid():N}");
        Directory.CreateDirectory(folder);

        try
        {
            using var monitor = new ObservableFileMonitor(folder, "watched.txt");
            monitor.Initialize();
            var firstWatcher = GetWatcher(monitor);

            monitor.Initialize();

            Assert.Multiple(() =>
            {
                Assert.That(firstWatcher, Is.Not.Null);
                Assert.That(GetWatcher(monitor), Is.SameAs(firstWatcher));
            });

            monitor.Dispose();
            Assert.That(GetWatcher(monitor), Is.Null);
            Assert.Throws<ObjectDisposedException>(() => monitor.Initialize());
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Test]
    public void Initialize_WhenActivationFails_RollsBackAndCanRetry()
    {
        var folder = Path.Combine(Path.GetTempPath(), $"core-models-monitor-retry-{Guid.NewGuid():N}");
        Directory.CreateDirectory(folder);

        try
        {
            using var monitor = new FailingFirstActivationFileMonitor(folder, "watched.txt");

            Assert.Throws<IOException>(() => monitor.Initialize());
            Assert.That(GetWatcher(monitor), Is.Null);

            Assert.DoesNotThrow(() => monitor.Initialize());
            Assert.That(GetWatcher(monitor), Is.Not.Null);
        }
        finally
        {
            if (Directory.Exists(folder))
                Directory.Delete(folder, recursive: true);
        }
    }

    // Every Initialize caller waits inside Initialize before competing for _watcherGate. The
    // monitor records each allocated watcher, so a regression that lets callers overwrite one
    // another is detected even though _watcher is null after Dispose. Also proves the
    // _watcherGate lock serializes concurrent Initialize()/Dispose() calls on the same
    // instance - no unexpected exceptions, no leaked watcher.
    [Test]
    public void ConcurrentInitializeAndDispose_DisposesEveryAllocatedWatcher()
    {
        var folder = Path.Combine(Path.GetTempPath(), $"core-models-monitor-race-{Guid.NewGuid():N}");
        Directory.CreateDirectory(folder);

        try
        {
            const int initializerCount = 32;
            using var initializeBarrier = new Barrier(initializerCount);
            var monitor = new TrackingObservableFileMonitor(folder, "watched.txt", initializeBarrier);
            var unexpected = new ConcurrentBag<Exception>();

            var initializers = Enumerable.Range(0, initializerCount)
                .Select(_ => Task.Factory.StartNew(() =>
                {
                    try
                    {
                        monitor.Initialize();
                    }
                    catch (ObjectDisposedException)
                    {
                        // Expected when a concurrent Dispose() wins the race first.
                    }
                    catch (Exception ex)
                    {
                        unexpected.Add(ex);
                    }
                }, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default))
                .ToArray();

            Assert.That(Task.WaitAll(initializers, TimeSpan.FromSeconds(10)), Is.True,
                "All concurrent Initialize callers must reach the coordinated first-use point.");

            RunConcurrently(32, () =>
            {
                try
                {
                    monitor.Dispose();
                }
                catch (Exception ex)
                {
                    unexpected.Add(ex);
                }
            });

            Assert.Multiple(() =>
            {
                Assert.That(unexpected, Is.Empty,
                    () => string.Join(Environment.NewLine, unexpected.Select(e => e.ToString())));
                Assert.That(monitor.CreatedWatchers, Has.Count.EqualTo(1),
                    "Concurrent Initialize calls must not allocate watchers that can be overwritten.");
                Assert.That(monitor.CreatedWatchers, Is.All.Matches<TrackingFileSystemWatcher>(watcher => watcher is { IsDisposed: true }),
                    "Dispose must release every watcher that was allocated during concurrent initialization.");
                Assert.That(GetWatcher(monitor), Is.Null);
                Assert.Throws<ObjectDisposedException>(() => monitor.Initialize());
            });
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Test]
    public void OnFileChanged_AfterSubjectDisposed_DropsNotificationInsteadOfThrowing()
    {
        // Dispose() can dispose FileSubject between OnFileChanged's _disposed check and OnNext (the raise happens
        // outside the gate). A late FileSystemWatcher callback must not throw on the watcher's thread-pool thread.
        var monitor = new ObservableFileMonitor(Path.GetTempPath(), "watched.txt");
        monitor.FileSubject.Dispose();

        var onFileChanged = typeof(ObservableFileMonitor).GetMethod("OnFileChanged", BindingFlags.NonPublic | BindingFlags.Instance)!;
        var args = new FileSystemEventArgs(WatcherChangeTypes.Changed, Path.GetTempPath(), "watched.txt");

        Assert.DoesNotThrow(() => onFileChanged.Invoke(monitor, new object[] { this, args }));
    }

    // Safety timeout only guards against a hung test run; the deadlock timeout is how long Dispose/Initialize may
    // take while a subscriber is blocked. They are deliberately separate so a slow CI box cannot fake a deadlock.
    private static readonly TimeSpan SafetyTimeout = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan DeadlockTimeout = TimeSpan.FromSeconds(5);

    // Returns true when the task completes within the timeout, false otherwise. Uses Task.WaitAsync(timeout) rather
    // than Task.WhenAny(task, Task.Delay(...)), which trips CA2027 under TreatWarningsAsErrors in CI.
    private static async Task<bool> CompletesWithinAsync(Task task, TimeSpan timeout)
    {
        try
        {
            await task.WaitAsync(timeout);
            return true;
        }
        catch (TimeoutException)
        {
            return false;
        }
    }

    [Test]
    public async Task Notification_BlockingSubscriber_DoesNotDeadlockConcurrentDisposeAndInitialize()
    {
        var folder = Path.Combine(Path.GetTempPath(), $"core-models-monitor-onnext-{Guid.NewGuid():N}");
        Directory.CreateDirectory(folder);

        try
        {
            var monitor = new ObservableFileMonitor(folder, "watched.txt");
            monitor.Initialize();

            var subscriberEntered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var releaseSubscriber = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var subscriberReleased = false; // written/read only on the notifier thread; read by test after notifier completes

            using var subscription = monitor.Observable.Subscribe(_ =>
            {
                subscriberEntered.TrySetResult();
                releaseSubscriber.Task.Wait(SafetyTimeout);
                subscriberReleased = releaseSubscriber.Task.IsCompleted;
            });

            var notifier = Task.Factory.StartNew(() => monitor.RaiseChanged(Path.Combine(folder, "watched.txt")),
                CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);

            await subscriberEntered.Task.WaitAsync(SafetyTimeout);

            var initializer = Task.Factory.StartNew(() =>
            {
                try { monitor.Initialize(); }
                catch (ObjectDisposedException) { }
            }, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
            var disposer = Task.Factory.StartNew(() => monitor.Dispose(),
                CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);

            var both = Task.WhenAll(initializer, disposer);
            var noDeadlock = await CompletesWithinAsync(both, DeadlockTimeout);

            releaseSubscriber.TrySetResult();
            await notifier.WaitAsync(SafetyTimeout);
            await both.WaitAsync(SafetyTimeout);

            Assert.Multiple(() =>
            {
                Assert.That(noDeadlock, Is.True,
                    "Dispose/Initialize must not block while a subscriber is handling a notification.");
                Assert.That(subscriberReleased, Is.True);
            });
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Test]
    public void Notification_AfterDispose_IsDroppedNotThrown()
    {
        var monitor = new ObservableFileMonitor(Path.GetTempPath(), "watched.txt");
        var received = 0;
        monitor.Observable.Subscribe(_ => Interlocked.Increment(ref received));
        monitor.Dispose();

        Assert.DoesNotThrow(() => monitor.RaiseChanged(Path.Combine(Path.GetTempPath(), "watched.txt")));
        Assert.That(received, Is.Zero);
    }

    [Test]
    public async Task Notification_RacingDispose_IsDroppedNotThrown()
    {
        var path = Path.Combine(Path.GetTempPath(), "watched.txt");
        const int rounds = 50;

        for (var i = 0; i < rounds; i++)
        {
            var monitor = new ObservableFileMonitor(Path.GetTempPath(), "watched.txt");
            using var sub = monitor.Observable.Subscribe(_ => { });
            using var barrier = new Barrier(2);

            var notifier = Task.Factory.StartNew(() =>
            {
                barrier.SignalAndWait(SafetyTimeout);
                for (var n = 0; n < 20; n++) monitor.RaiseChanged(path);
            }, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
            var disposer = Task.Factory.StartNew(() =>
            {
                barrier.SignalAndWait(SafetyTimeout);
                monitor.Dispose();
            }, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);

            await Task.WhenAll(notifier, disposer).WaitAsync(SafetyTimeout);
        }
    }

    [Test]
    public async Task Notification_DisposeWhileSubscriberBlocked_CompletesAndLateNotificationIsDropped()
    {
        var path = Path.Combine(Path.GetTempPath(), "watched.txt");
        var monitor = new ObservableFileMonitor(Path.GetTempPath(), "watched.txt");
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        monitor.Observable.Subscribe(_ => { entered.TrySetResult(); release.Task.Wait(SafetyTimeout); });

        var notifier = Task.Factory.StartNew(() => monitor.RaiseChanged(path),
            CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
        await entered.Task.WaitAsync(SafetyTimeout);

        var disposer = Task.Factory.StartNew(() => monitor.Dispose(),
            CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
        var disposeReturned = await CompletesWithinAsync(disposer, DeadlockTimeout);

        release.TrySetResult();
        await notifier.WaitAsync(SafetyTimeout); // must not throw
        await disposer.WaitAsync(SafetyTimeout);

        Assert.That(disposeReturned, Is.True, "Dispose must not wait for a blocked subscriber.");
        Assert.DoesNotThrow(() => monitor.RaiseChanged(path));
    }

    private static ConcurrentDictionary<string, TimeStamp> GetActiveStamps()
    {
        var field = typeof(TimeStamp).GetField("_stamps", BindingFlags.NonPublic | BindingFlags.Static);
        return (ConcurrentDictionary<string, TimeStamp>)field!.GetValue(null)!;
    }

    private static FileSystemWatcher? GetWatcher(ObservableFileMonitor monitor)
    {
        var field = typeof(ObservableFileMonitor).GetField("_watcher", BindingFlags.NonPublic | BindingFlags.Instance);
        return (FileSystemWatcher?)field!.GetValue(monitor);
    }

    private static void RunConcurrently(int workerCount, Action action)
    {
        using var barrier = new Barrier(workerCount);
        var workers = Enumerable.Range(0, workerCount)
            .Select(_ => Task.Factory.StartNew(() =>
            {
                barrier.SignalAndWait(TimeSpan.FromSeconds(10));
                action();
            }, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default))
            .ToArray();

        Assert.That(Task.WaitAll(workers, TimeSpan.FromSeconds(10)), Is.True,
            "All workers must execute after reaching the same concurrent first-use barrier.");
    }

    private sealed class TrackingObservableFileMonitor : ObservableFileMonitor
    {
        private readonly Barrier _initializeBarrier;

        public TrackingObservableFileMonitor(string folder, string file, Barrier initializeBarrier)
            : base(folder, file)
        {
            _initializeBarrier = initializeBarrier;
        }

        public ConcurrentBag<TrackingFileSystemWatcher> CreatedWatchers { get; } = new();

        protected override void OnInitializeStarting()
        {
            _initializeBarrier.SignalAndWait(TimeSpan.FromSeconds(10));
        }

        protected override FileSystemWatcher CreateWatcher()
        {
            var watcher = new TrackingFileSystemWatcher();
            CreatedWatchers.Add(watcher);
            return watcher;
        }
    }

    private sealed class TrackingFileSystemWatcher : FileSystemWatcher
    {
        public bool IsDisposed { get; private set; }

        protected override void Dispose(bool disposing)
        {
            IsDisposed = true;
            base.Dispose(disposing);
        }
    }

    private sealed class FailingFirstActivationFileMonitor : ObservableFileMonitor
    {
        private bool _failFirstActivation = true;

        public FailingFirstActivationFileMonitor(string folder, string file)
            : base(folder, file)
        {
        }

        protected override void EnableRaisingEvents(FileSystemWatcher watcher)
        {
            if (_failFirstActivation)
            {
                _failFirstActivation = false;
                throw new IOException("Simulated transient watcher activation failure.");
            }

            base.EnableRaisingEvents(watcher);
        }
    }
}

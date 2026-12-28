using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Reflection;
using EasyReasy.Plugins.Tests.TestUtilities;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Catalog = EasyReasy.Plugins.PluginCatalog<string, System.Collections.Generic.IReadOnlyList<string>>;
using Step = System.Func<string, System.Threading.CancellationToken, System.Threading.Tasks.Task>;

namespace EasyReasy.Plugins.Tests
{
    /// <summary>What a hosted service of a plugin's does to the server it runs in, which each test starts: nothing, however it fails.</summary>
    [TestClass]
    public sealed class PluginHostedServiceTests : IDisposable
    {
        private const string Service = "PluginHostedService";
        private const string Background = "PluginBackgroundService";

        private static readonly TimeSpan Patience = TimeSpan.FromSeconds(20);
        private static readonly TimeSpan Short = TimeSpan.FromMilliseconds(200);

        private static readonly string[] AllSteps =
            ["constructor", "StartingAsync", "StartAsync", "StartedAsync", "StoppingAsync", "StopAsync", "StoppedAsync", "Dispose"];

        private readonly PluginFolders _folders = new PluginFolders();
        private readonly SampleHost _host = new SampleHost();
        private readonly ConcurrentQueue<string> _steps = new ConcurrentQueue<string>();
        private readonly RecordingLogger _logger = new RecordingLogger();

        /// <summary>What a step that is to block its thread waits for, set when the test ends, however it does.</summary>
        private readonly ManualResetEventSlim _release = new ManualResetEventSlim();

        /// <summary>What the service does at each step, after the step is kept in <see cref="_steps"/>.</summary>
        private Step _on = (step, token) => Task.CompletedTask;

        [TestMethod]
        [DataRow("constructor")]
        [DataRow("StartingAsync")]
        [DataRow("StartAsync")]
        [DataRow("StartedAsync")]
        public async Task StartAsync_ServiceThrowing_ServesWithTheReason(string failing)
        {
            _on = (step, token) => step == failing ? throw new InvalidOperationException("Told to fail.") : Task.CompletedTask;
            await using WebApplication app = Build(AddOwn(Service));

            await app.StartAsync().WaitAsync(Patience);

            await AssertServesAsync(app);
            AssertProblems(app, "PluginHostedService could not be started: Told to fail.");
            Assert.AreEqual("Told to fail.", _logger.Exceptions.Single()?.Message);
            Assert.AreEqual("Error: The hosted service PluginHostedService of the plugin sample could not be started. The server goes on without it.", _logger.Messages.Single());
        }

        [TestMethod]
        public async Task StopAsync_ServiceWhoseStartFailed_IsToldToStopAndNotThatTheServerStarted()
        {
            _on = (step, token) => step == "StartAsync" ? throw new InvalidOperationException("Told to fail.") : Task.CompletedTask;
            await using WebApplication app = Build(AddOwn(Service));
            await app.StartAsync().WaitAsync(Patience);

            await app.StopAsync().WaitAsync(Patience);

            CollectionAssert.AreEqual(new[] { "constructor", "StartingAsync", "StartAsync", "StoppingAsync", "StopAsync", "StoppedAsync" }, _steps.ToArray());
        }

        [TestMethod]
        [DataRow(false)]
        [DataRow(true)]
        public async Task StopAsync_ServiceThatIsWell_HasGoneThroughEachStepOnce(bool concurrently)
        {
            await using (WebApplication app = Build(AddOwn(Service), Concurrently(concurrently)))
            {
                await app.StartAsync().WaitAsync(Patience);
                AssertProblems(app);
                await app.StopAsync().WaitAsync(Patience);
                AssertProblems(app);
            }

            CollectionAssert.AreEqual(AllSteps, _steps.ToArray());
            Assert.AreEqual(0, _logger.Messages.Count);
        }

        [TestMethod]
        public async Task ExecuteAsync_ThrowingLater_LeavesTheServerRunningWithTheReason()
        {
            TaskCompletionSource work = new TaskCompletionSource();
            _on = (step, token) => work.Task;
            await using WebApplication app = Build(AddOwn(Background));
            await app.StartAsync().WaitAsync(Patience);
            AssertProblems(app);

            work.SetException(new InvalidOperationException("Told to fail."));

            await UntilAsync(() => ProblemsOf(app).Count > 0);
            Assert.AreEqual(
                new HostedServiceProblem { Service = "PluginBackgroundService", Kind = HostedServiceProblemKind.Stopped, Reason = "Told to fail." },
                ProblemsOf(app).Single());
            Assert.IsFalse(app.Lifetime.ApplicationStopping.IsCancellationRequested);
            await AssertServesAsync(app);
        }

        [TestMethod]
        public async Task ExecuteAsync_EndingByItsCancellationAsTheServerStops_IsNoFailure()
        {
            _on = (step, token) => Task.Delay(Timeout.Infinite, token);
            await using WebApplication app = Build(AddOwn(Background));
            await app.StartAsync().WaitAsync(Patience);

            await app.StopAsync().WaitAsync(Patience);

            Assert.AreEqual("ExecuteAsync", _steps.Single());
            AssertProblems(app);
            Assert.AreEqual(0, _logger.Messages.Count);
        }

        [TestMethod]
        public async Task ExecuteAsync_EndingByACancellationOfItsOwn_IsAFailure()
        {
            _on = (step, token) => throw new OperationCanceledException("Gave up.");
            await using WebApplication app = Build(AddOwn(Background));

            await app.StartAsync().WaitAsync(Patience);

            await UntilAsync(() => ProblemsOf(app).Count > 0);
            AssertProblems(app, "PluginBackgroundService stopped: Gave up.");
        }

        [TestMethod]
        [DataRow(false)]
        [DataRow(true)]
        public async Task StartAsync_ServiceThatDoesNotEndItsStart_ServesAndTellsUntilItHas(bool blocking)
        {
            TaskCompletionSource released = new TaskCompletionSource();
            _on = (step, token) =>
            {
                if (step != "StartAsync")
                {
                    return Task.CompletedTask;
                }

                if (blocking)
                {
                    _release.Wait(CancellationToken.None);
                }

                return blocking ? Task.CompletedTask : released.Task;
            };
            _host.StartLimit = Short;
            await using WebApplication app = Build(AddOwn(Service));
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("sv-SE");

            await app.StartAsync().WaitAsync(Patience);

            await AssertServesAsync(app);
            AssertProblems(app, "PluginHostedService has not started yet: It has taken longer than 0.2 seconds.");
            Assert.AreEqual("Error: The hosted service PluginHostedService of the plugin sample has not started within 00:00:00.2000000. The server goes on without waiting for it.", _logger.Messages.Single());
            CollectionAssert.DoesNotContain(_steps, "StartedAsync");

            _release.Set();
            released.SetResult();
            await UntilAsync(() => ProblemsOf(app).Count == 0);
            CollectionAssert.AreEqual(AllSteps[..4], _steps.ToArray());
        }

        [TestMethod]
        public async Task StartAsync_ServiceThatFailsAfterTheLimit_TellsWhy()
        {
            TaskCompletionSource start = new TaskCompletionSource();
            _on = (step, token) => step == "StartAsync" ? start.Task : Task.CompletedTask;
            _host.StartLimit = Short;
            await using WebApplication app = Build(AddOwn(Service));
            await app.StartAsync().WaitAsync(Patience);

            start.SetException(new InvalidOperationException("Told to fail."));

            await UntilAsync(() => ProblemsOf(app).Single().Kind != HostedServiceProblemKind.Late);
            AssertProblems(app, "PluginHostedService could not be started: Told to fail.");
        }

        [TestMethod]
        public async Task StartAsync_EachStepWithinTheLimitButNotAllTogether_WaitsNoLongerThanTheLimit()
        {
            TaskCompletionSource started = new TaskCompletionSource();
            _on = (step, token) => step switch
            {
                "StartingAsync" => Task.Delay(TimeSpan.FromSeconds(1), CancellationToken.None),
                "StartAsync" => started.Task,
                _ => Task.CompletedTask,
            };
            _host.StartLimit = TimeSpan.FromSeconds(3);
            await using WebApplication app = Build(AddOwn(Service));

            long began = Environment.TickCount64;
            await app.StartAsync().WaitAsync(Patience);
            long took = Environment.TickCount64 - began;
            started.SetResult();

            // Three seconds for each step would be seven: one, and three for each of the others.
            Assert.IsTrue(took < 6000, $"It took {took} ms.");
        }

        [TestMethod]
        public async Task StartAsync_WithoutALimit_WaitsForTheService()
        {
            _on = (step, token) => step == "StartAsync" ? Task.Delay(Short, CancellationToken.None) : Task.CompletedTask;
            _host.StartLimit = Timeout.InfiniteTimeSpan;
            await using WebApplication app = Build(AddOwn(Service));

            await app.StartAsync().WaitAsync(Patience);

            CollectionAssert.AreEqual(AllSteps[..4], _steps.ToArray());
        }

        [TestMethod]
        public async Task StopAsync_WhileTheServiceStarts_CancelsItsStartAndThenTellsItToStop()
        {
            _on = async (step, token) =>
            {
                if (step == "StartAsync")
                {
                    try
                    {
                        await Task.Delay(Timeout.Infinite, token);
                    }
                    finally
                    {
                        await Task.Delay(Short, CancellationToken.None);
                        _steps.Enqueue("its start ended");
                    }
                }
            };
            _host.StartLimit = Short;
            await using WebApplication app = Build(AddOwn(Service));
            await app.StartAsync().WaitAsync(Patience);

            await app.StopAsync().WaitAsync(Patience);

            CollectionAssert.AreEqual(
                new[] { "constructor", "StartingAsync", "StartAsync", "its start ended", "StoppingAsync", "StopAsync", "StoppedAsync" },
                _steps.ToArray());
            AssertProblems(app);
        }

        [TestMethod]
        [DataRow("StartAsync")]
        [DataRow("StopAsync")]
        public async Task StopAsync_ServiceThatNeverEndsAStep_StopsInTheServersOwnTimeWithoutAnotherStep(string endless)
        {
            _on = (step, token) =>
            {
                if (step == endless)
                {
                    _release.Wait(CancellationToken.None);
                }

                return Task.CompletedTask;
            };
            _host.StartLimit = Short;
            WebApplication app = Build(AddOwn(Service), services => services.Configure<HostOptions>(options => options.ShutdownTimeout = TimeSpan.FromSeconds(1)));
            await app.StartAsync().WaitAsync(Patience);

            await app.StopAsync().WaitAsync(Patience);
            _release.Set();

            // Nothing tells that a step is not to come; one that did would come at once.
            await Task.Delay(Short);
            Assert.AreEqual(endless, _steps.Last());
            Assert.AreEqual(
                "Warning: The hosted service PluginHostedService of the plugin sample did not finish starting or stopping in time. The server stops without waiting for it.",
                _logger.Messages.Single(message => message.StartsWith("Warning", StringComparison.Ordinal)));
            await app.DisposeAsync();
        }

        /// <summary>As at Ctrl+C or SIGTERM: long before the server's time to stop is up, which is 30 seconds, and not after a grace for each.</summary>
        [TestMethod]
        [DataRow(false)]
        [DataRow(true)]
        public async Task StopApplication_ServicesThatDoNotEndTheirStart_ShareOneGrace(bool concurrently)
        {
            TimeSpan took = await StopWithTwoStillStartingAsync(TimeSpan.FromSeconds(2), concurrently, app =>
            {
                app.Lifetime.StopApplication();
                return app.StopAsync();
            });

            Assert.IsTrue(took > 0.9 * _host.StartGrace && took < 1.9 * _host.StartGrace, $"It took {took}.");
        }

        /// <summary>The host tells one that it stops only once the one before has answered.</summary>
        [TestMethod]
        public async Task StopAsync_ServicesThatDoNotEndTheirStart_HaveAGraceEachInTurn()
        {
            TimeSpan took = await StopWithTwoStillStartingAsync(TimeSpan.FromMilliseconds(500), concurrently: false, app => app.StopAsync());

            Assert.IsTrue(took > 1.8 * _host.StartGrace, $"It took {took}.");
        }

        /// <summary>The grace is for a start alone, also where that was still to end as the server began to stop.</summary>
        [TestMethod]
        [DataRow(false)]
        [DataRow(true)]
        public async Task StopAsync_ServiceThatTakesLongToStop_HasTheServersWholeTime(bool stillStarting)
        {
            _host.StartGrace = TimeSpan.FromMilliseconds(500);
            _on = async (step, token) =>
            {
                if (step == "StartAsync" && stillStarting)
                {
                    await Task.Delay(Timeout.Infinite, token);
                }
                else if (step == "StopAsync")
                {
                    await Task.Delay(3 * _host.StartGrace.Value, token);
                }
            };
            _host.StartLimit = Short;
            await using WebApplication app = Build(AddOwn(Service));
            await app.StartAsync().WaitAsync(Patience);

            await app.StopAsync().WaitAsync(Patience);

            Assert.AreEqual("StoppedAsync", _steps.Last());
            Assert.IsFalse(_logger.Messages.Any(message => message.StartsWith("Warning", StringComparison.Ordinal)));
        }

        [TestMethod]
        public void HostedServiceStartGrace_NotSet_IsFiveSeconds()
        {
            Assert.AreEqual(TimeSpan.FromSeconds(5), _host.Loader().HostedServiceStartGrace);
        }

        [TestMethod]
        public async Task StopAsync_ServiceThrowing_StopsAndLogsIt()
        {
            _on = (step, token) => step == "StopAsync" ? throw new InvalidOperationException("Told to fail.") : Task.CompletedTask;
            await using WebApplication app = Build(AddOwn(Service));
            await app.StartAsync().WaitAsync(Patience);

            await app.StopAsync().WaitAsync(Patience);

            Assert.AreEqual("StoppedAsync", _steps.Last());
            Assert.AreEqual("Error: The hosted service PluginHostedService of the plugin sample could not be stopped.", _logger.Messages.Single());
            Assert.AreEqual("Told to fail.", _logger.Exceptions.Single()?.Message);
        }

        [TestMethod]
        public async Task StartAsync_CancelledByTheServer_IsCancelledAndNoFailureOfTheService()
        {
            using CancellationTokenSource cancellation = new CancellationTokenSource();
            _on = async (step, token) =>
            {
                if (step == "StartAsync")
                {
                    await cancellation.CancelAsync();
                    await Task.Delay(Timeout.Infinite, token);
                }
            };
            await using WebApplication app = Build(AddOwn(Service));

            await Assert.ThrowsExceptionAsync<TaskCanceledException>(() => app.StartAsync(cancellation.Token).WaitAsync(Patience));

            AssertProblems(app);
            Assert.AreEqual(0, _logger.Messages.Count);
        }

        [TestMethod]
        public async Task StartAsync_ServicesStartedAndStoppedTogether_EachFaresOnItsOwn()
        {
            _on = (step, token) => step switch
            {
                "StartAsync" => throw new InvalidOperationException("Told to fail."),
                "ExecuteAsync" => Task.Delay(Timeout.Infinite, token),
                _ => Task.CompletedTask,
            };
            await using WebApplication app = Build(services => { AddOwn(Service)(services); AddOwn(Background)(services); }, Concurrently(true));

            await app.StartAsync().WaitAsync(Patience);
            await AssertServesAsync(app);
            AssertProblems(app, "PluginHostedService could not be started: Told to fail.");
            await UntilAsync(() => _steps.Contains("ExecuteAsync"));
            await app.StopAsync().WaitAsync(Patience);

            AssertProblems(app, "PluginHostedService could not be started: Told to fail.");
        }

        /// <summary>However it is registered, it is guarded and made as often as without a guard.</summary>
        [TestMethod]
        [DataRow("AddAsASingletonToo", 1)]
        [DataRow("AddUndeclared", 1)]
        [DataRow("AddTheSameTwice", 2)]
        public async Task StartAsync_ServiceRegisteredAnotherWay_IsGuardedAndMadeOnceEach(string add, int services)
        {
            _on = (step, token) => step == "StartAsync" ? throw new InvalidOperationException("Told to fail.") : Task.CompletedTask;
            Type? own = null;
            await using WebApplication app = Build(registered =>
            {
                own = PluginTypes.Of(registered, Service);
                own.GetMethod(add)!.Invoke(null, [registered]);
            });

            await app.StartAsync().WaitAsync(Patience);
            _ = app.Services.GetService(own!);

            Assert.AreEqual(services, ProblemsOf(app).Count);
            Assert.AreEqual(services, _steps.Count(step => step == "constructor"));
        }

        [TestMethod]
        public async Task StartAsync_InstanceAsTheService_IsGuarded()
        {
            _on = (step, token) => step == "StartAsync" ? throw new InvalidOperationException("Told to fail.") : Task.CompletedTask;
            await using WebApplication app = Build(services =>
                services.AddSingleton((IHostedService)Activator.CreateInstance(PluginTypes.Of(services, Service), (Step)StepAsync)!));

            await app.StartAsync().WaitAsync(Patience);

            AssertProblems(app, "PluginHostedService could not be started: Told to fail.");
        }

        /// <summary>Its limit is used up when the server asks for the next step, which is no lateness of that step's.</summary>
        [TestMethod]
        [DataRow(false)]
        [DataRow(true)]
        public async Task StartedAsync_AfterAStartThatEndedLate_IsLateOnlyWhenItDoesNotEndItself(bool ending)
        {
            TaskCompletionSource start = new TaskCompletionSource();
            _on = async (step, token) =>
            {
                if (step == "StartAsync")
                {
                    await start.Task;
                }
                else if (step == "StartedAsync")
                {
                    await Task.Delay(ending ? TimeSpan.FromMilliseconds(100) : Timeout.InfiniteTimeSpan, token);
                    _steps.Enqueue("its last step ended");
                }
            };
            _host.StartLimit = TimeSpan.FromSeconds(1);
            WebApplication? app = null;
            async Task LetTheStartEndAsync()
            {
                AssertProblems(app!, "PluginHostedService has not started yet: It has taken longer than 1 seconds.");
                start.SetResult();
                await UntilAsync(() => ProblemsOf(app!).Count == 0);
            }

            app = Build(AddOwn(Service), afterLoading: services => services.AddHostedService(provider => new HostsStep(LetTheStartEndAsync)));
            await using WebApplication disposed = app;

            await app.StartAsync().WaitAsync(Patience);

            AssertProblems(app);
            if (ending)
            {
                await UntilAsync(() => _steps.Contains("its last step ended"));
                Assert.AreEqual(1, _logger.Messages.Count);
            }
            else
            {
                await UntilAsync(() => ProblemsOf(app).Count > 0);
                Assert.AreEqual(2, _logger.Messages.Count);
            }
        }

        /// <summary>As Ctrl+C and SIGTERM do. What the plugin does as its token is cancelled is no more the server's than the rest.</summary>
        [TestMethod]
        [DataRow("nothing")]
        [DataRow("blocks")]
        [DataRow("throws")]
        public async Task StopApplication_WhileTheServiceStarts_StopsWhateverTheServiceDoesAtItsCancellation(string does)
        {
            _on = async (step, token) =>
            {
                if (step == "StartAsync")
                {
                    TaskCompletionSource cancelled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                    using CancellationTokenRegistration registration = token.Register(() =>
                    {
                        cancelled.SetResult();
                        if (does == "blocks")
                        {
                            _release.Wait(CancellationToken.None);
                        }
                        else if (does == "throws")
                        {
                            throw new InvalidOperationException("Told to fail.");
                        }
                    });
                    _steps.Enqueue("waiting");
                    await cancelled.Task;
                    token.ThrowIfCancellationRequested();
                }
            };
            WebApplication app = Build(AddOwn(Service), services => services.Configure<HostOptions>(options => options.ShutdownTimeout = TimeSpan.FromSeconds(1)));
            Task started = app.StartAsync();
            await UntilAsync(() => _steps.Contains("waiting"));

            await Task.Run(app.Lifetime.StopApplication).WaitAsync(Patience);
            await Assert.ThrowsExceptionAsync<TaskCanceledException>(() => started.WaitAsync(Patience));
            await app.StopAsync().WaitAsync(Patience);

            AssertProblems(app);
            Assert.AreEqual(does == "blocks" ? "waiting" : "StoppedAsync", _steps.Last());
            await UntilAsync(() => _logger.Messages.Count == (does == "nothing" ? 0 : 1));
            _release.Set();
            await app.DisposeAsync();
        }

        [TestMethod]
        [DataRow("blocks")]
        [DataRow("throws")]
        public async Task StopAsync_ServiceDoingSoAtTheCancellationOfItsStop_StopsInTheServersOwnTime(string does)
        {
            _on = async (step, token) =>
            {
                if (step == "StopAsync")
                {
                    using CancellationTokenRegistration registration = token.Register(() =>
                    {
                        if (does == "blocks")
                        {
                            _release.Wait(CancellationToken.None);
                        }

                        throw new InvalidOperationException("Told to fail.");
                    });
                    await Task.Run(() => _release.Wait(CancellationToken.None), CancellationToken.None);
                }
            };
            WebApplication app = Build(AddOwn(Service), services => services.Configure<HostOptions>(options => options.ShutdownTimeout = Short));
            await app.StartAsync().WaitAsync(Patience);

            await app.StopAsync().WaitAsync(Patience);

            _release.Set();
            await app.DisposeAsync();
        }

        /// <summary>Another has used the time up. The service still gets to put its things in order, as it would without a guard.</summary>
        [TestMethod]
        public async Task StopAsync_WithNoTimeLeft_LetsAServiceThatIsWellEndItsStop()
        {
            _on = async (step, token) =>
            {
                if (step == "StopAsync")
                {
                    await Task.Delay(100, CancellationToken.None);
                    _steps.Enqueue("cleaned up");
                }
            };
            await using WebApplication app = Build(AddOwn(Service));
            await app.StartAsync().WaitAsync(Patience);
            IHostedService guard = app.Services.GetServices<IHostedService>().OfType<HostedServiceGuard>().Single();

            await guard.StopAsync(new CancellationToken(canceled: true)).WaitAsync(Patience);

            Assert.AreEqual("cleaned up", _steps.Last());
            Assert.AreEqual(0, _logger.Messages.Count);
        }

        [TestMethod]
        public async Task StartAsync_ServiceThrowingAnExceptionThatWrapsAnother_TellsTheCause()
        {
            _on = (step, token) => step == "StartAsync"
                ? throw new TargetInvocationException(new InvalidOperationException("Told to fail."))
                : Task.CompletedTask;
            await using WebApplication app = Build(AddOwn(Service));

            await app.StartAsync().WaitAsync(Patience);

            AssertProblems(app, "PluginHostedService could not be started: Told to fail.");
        }

        [TestMethod]
        public async Task ProblemsOf_OneOfTwoPluginsFailing_AreItsOwnAlone()
        {
            _on = (step, token) => step == "StartAsync" ? throw new InvalidOperationException("Told to fail.") : Task.CompletedTask;
            _folders.AddSample("other");
            bool first = true;
            await using WebApplication app = Build(services =>
            {
                AddOwn(first ? Background : Service)(services);
                first = false;
            });

            await app.StartAsync().WaitAsync(Patience);

            AssertProblems(app, "PluginHostedService could not be started: Told to fail.");
            Assert.AreEqual(0, app.Services.GetRequiredService<Catalog>().ProblemsOf("other").Count);
        }

        [TestMethod]
        public async Task LoadAll_HostedServicesOfThePluginsOwnAndShared_KeepTheirOrder()
        {
            await using WebApplication app = Build(services =>
            {
                AddOwn(Service)(services);
                services.AddHostedService<HostsOwn>();
                AddOwn(Background)(services);
            });

            string[] all = app.Services.GetServices<IHostedService>().Select(service => service.GetType().Name).ToArray();

            int own = Array.IndexOf(all, nameof(HostsOwn));
            CollectionAssert.AreEqual(new[] { nameof(HostedServiceGuard), nameof(HostsOwn), nameof(HostedServiceGuard) }, all[(own - 1)..(own + 2)]);
        }

        [TestMethod]
        public void HostedServiceStartLimit_NotOverridden_IsThirtySeconds()
        {
            Assert.AreEqual(TimeSpan.FromSeconds(30), _host.HostedServiceStartLimit);
        }

        [TestMethod]
        [DataRow(-5000)]
        [DataRow(0)]
        [DataRow(double.MaxValue)]
        public void Constructor_LimitThatCannotBeWaitedFor_Throws(double milliseconds)
        {
            _host.StartLimit = milliseconds == double.MaxValue ? TimeSpan.MaxValue : TimeSpan.FromMilliseconds(milliseconds);

            InvalidOperationException exception = Assert.ThrowsException<InvalidOperationException>(() => _host.Loader());

            StringAssert.StartsWith(exception.Message, "SampleHost.HostedServiceStartLimit is ");
        }

        [TestMethod]
        public void LoadAll_HostedServiceNeedingWhatIsNotRegistered_SkipsThePlugin()
        {
            _host.OnServices = services => services.AddSingleton(typeof(IHostedService), PluginTypes.Of(services, Service));
            _folders.AddSample("sample");

            Catalog catalog = _host.Loader().LoadAll(_folders.Root, WebApplication.CreateBuilder().Services.AddControllers(), NullLogger.Instance);

            StringAssert.StartsWith(catalog.Skipped.Single().Reason, "One of its services cannot be made: ");
        }

        /// <summary>The framework's own that each adds is there once, and the host's own are as they were.</summary>
        [TestMethod]
        public void LoadAll_HostedServicesOfSharedClasses_StayAsTheyAre()
        {
            IMvcBuilder mvc = WebApplication.CreateBuilder().Services.AddControllers();
            mvc.Services.AddHostedService<HostsOwn>();
            ServiceDescriptor[] before = mvc.Services.Where(service => service.ServiceType == typeof(IHostedService)).ToArray();
            _host.OnServices = services => services.AddHealthChecks();
            _folders.AddSample("first");
            _folders.AddSample("second");

            Catalog catalog = _host.Loader().LoadAll(_folders.Root, mvc, NullLogger.Instance);

            Assert.AreEqual(2, catalog.Loaded.Count);
            ServiceDescriptor[] after = mvc.Services.Where(service => service.ServiceType == typeof(IHostedService)).ToArray();
            CollectionAssert.AreEqual(before, after[..^1]);
            Assert.AreEqual(typeof(HealthCheckService).Assembly, after[^1].ImplementationType!.Assembly);
        }

        [TestMethod]
        public void ProblemsOf_IdThatIsNotLoaded_IsEmpty()
        {
            Assert.AreEqual(0, Catalog.Empty.ProblemsOf("missing").Count);
            Assert.AreEqual(0, _host.Loader().LoadAll(_folders.Root, WebApplication.CreateBuilder().Services.AddControllers(), NullLogger.Instance).ProblemsOf("missing").Count);
        }

        public void Dispose()
        {
            _release.Set();
            _folders.Dispose();
        }

        private static Action<IServiceCollection> AddOwn(string service)
        {
            return services => services.AddSingleton(typeof(IHostedService), PluginTypes.Of(services, service));
        }

        private static Action<IServiceCollection> Concurrently(bool concurrently)
        {
            return services => services.Configure<HostOptions>(options =>
            {
                options.ServicesStartConcurrently = concurrently;
                options.ServicesStopConcurrently = concurrently;
            });
        }

        private static IReadOnlyList<HostedServiceProblem> ProblemsOf(WebApplication app)
        {
            return app.Services.GetRequiredService<Catalog>().ProblemsOf("sample");
        }

        private static void AssertProblems(WebApplication app, params string[] problems)
        {
            CollectionAssert.AreEqual(problems, ProblemsOf(app).Select(problem => problem.ToString()).ToArray());
        }

        private static async Task AssertServesAsync(WebApplication app)
        {
            Assert.AreEqual(HttpStatusCode.OK, (await app.GetTestClient().GetAsync("/host")).StatusCode);
        }

        private static async Task UntilAsync(Func<bool> condition)
        {
            using CancellationTokenSource patience = new CancellationTokenSource(Patience);
            while (!condition())
            {
                await Task.Delay(10, patience.Token);
            }
        }

        private Task StepAsync(string step, CancellationToken cancellationToken)
        {
            _steps.Enqueue(step);
            return _on(step, cancellationToken);
        }

        /// <summary>
        /// Stops a server, as <paramref name="stop"/> does, two of whose services are still starting, and answers how long that
        /// took. Their starts end once it has stopped, which must have neither told to stop.
        /// </summary>
        private async Task<TimeSpan> StopWithTwoStillStartingAsync(TimeSpan grace, bool concurrently, Func<WebApplication, Task> stop)
        {
            TaskCompletionSource released = new TaskCompletionSource();
            _on = async (step, token) =>
            {
                if (step == "StartAsync")
                {
                    await released.Task;
                    _steps.Enqueue("its start ended");
                }
            };
            _host.StartLimit = Short;
            _host.StartGrace = grace;
            await using WebApplication app = Build(services => { AddOwn(Service)(services); AddOwn(Service)(services); }, Concurrently(concurrently));
            await app.StartAsync().WaitAsync(Patience);

            long began = Stopwatch.GetTimestamp();
            await stop(app).WaitAsync(Patience);
            TimeSpan took = Stopwatch.GetElapsedTime(began);

            Assert.AreEqual(2, _logger.Messages.Count(message => message.StartsWith("Warning", StringComparison.Ordinal)));
            released.SetResult();
            await UntilAsync(() => _steps.Count(step => step == "its start ended") == 2);

            // Nothing tells that a step is not to come; one that did would come at once.
            await Task.Delay(Short);
            CollectionAssert.DoesNotContain(_steps, "StoppingAsync");
            CollectionAssert.DoesNotContain(_steps, "StopAsync");
            return took;
        }

        /// <summary>A server with a plugin that registers what <paramref name="register"/> does.</summary>
        private WebApplication Build(Action<IServiceCollection> register, Action<IServiceCollection>? configure = null, Action<IServiceCollection>? afterLoading = null)
        {
            WebApplicationBuilder builder = WebApplication.CreateBuilder();
            builder.WebHost.UseTestServer();
            builder.Services.AddSingleton<Step>(StepAsync);
            builder.Logging.ClearProviders().AddProvider(new RecordingLoggerProvider(_logger));
            configure?.Invoke(builder.Services);
            _host.OnServices = register;
            _folders.AddSample("sample");

            Catalog catalog = _host.Loader().LoadAll(_folders.Root, builder.Services.AddControllers(), NullLogger.Instance);
            Assert.AreEqual(string.Empty, string.Join(Environment.NewLine, catalog.Skipped.Select(plugin => plugin.Reason)));

            afterLoading?.Invoke(builder.Services);
            WebApplication app = builder.Build();
            app.MapGet("/host", () => "the host's");
            return app;
        }

        /// <summary>A hosted service of the host's whose start is <paramref name="start"/>.</summary>
        private sealed class HostsStep(Func<Task> start) : IHostedService
        {
            public Task StartAsync(CancellationToken cancellationToken)
            {
                return start();
            }

            public Task StopAsync(CancellationToken cancellationToken)
            {
                return Task.CompletedTask;
            }
        }

        private sealed class HostsOwn : BackgroundService
        {
            protected override Task ExecuteAsync(CancellationToken stoppingToken)
            {
                return Task.CompletedTask;
            }
        }
    }
}

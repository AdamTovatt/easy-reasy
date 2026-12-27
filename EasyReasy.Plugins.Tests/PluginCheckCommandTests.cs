using EasyReasy.Plugins.Tests.TestUtilities;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Mvc.ApplicationParts;
using Microsoft.Extensions.DependencyInjection;
using SampleContract;

namespace EasyReasy.Plugins.Tests
{
    /// <summary><c>--check-plugin</c>, whose exit code and output an updater acts on.</summary>
    [TestClass]
    public sealed class PluginCheckCommandTests : IDisposable
    {
        private readonly PluginFolders _folders = new PluginFolders();
        private readonly SampleHost _host = new SampleHost();
        private readonly IMvcBuilder _mvc = WebApplication.CreateBuilder().Services.AddControllers();
        private readonly StringWriter _output = new StringWriter();
        private readonly StringWriter _errors = new StringWriter();
        private int _timesHostServicesWereMade;

        [TestMethod]
        public void Run_PluginTheHostLoads_IsZeroAndPreparesAndAddsNothing()
        {
            _host.OnPrepare = plugin => Assert.Fail("It was prepared.");
            ServiceDescriptor[] services = _mvc.Services.ToArray();
            ApplicationPart[] parts = _mvc.PartManager.ApplicationParts.ToArray();

            Assert.AreEqual(0, Run("--check-plugin", _folders.AddSample("sample")));

            Assert.AreEqual("This server loads the plugin sample 1.2.3.", _output.ToString().Trim());
            Assert.AreEqual(string.Empty, _errors.ToString());
            CollectionAssert.AreEqual(services, _mvc.Services.ToArray());
            CollectionAssert.AreEqual(parts, _mvc.PartManager.ApplicationParts.ToArray());
        }

        [TestMethod]
        public void Run_PluginThatCannotBeRead_IsOneWithTheReason()
        {
            Assert.AreEqual(1, Run("--check-plugin", _folders.Add("markdown", PluginFolders.Manifest("markdown", api: 99))));
            Assert.AreEqual("It is for plugin api 99, and this server's is 2.", _errors.ToString().Trim());
        }

        [TestMethod]
        public void Run_ControllerTheHostWouldFailToBuild_IsOneWithTheReason()
        {
            string folder = _folders.AddEmitted(assembly =>
            {
                assembly.AddEntry("Entry");
                assembly.AddController("{broken");
            });

            Assert.AreEqual(1, Run("--check-plugin", folder));
            StringAssert.StartsWith(_errors.ToString(), "Its controllers could not be built: ");
        }

        [TestMethod]
        [DataRow("--check-plugin")]
        [DataRow("--check-plugin", "--help")]
        [DataRow("--check-plugin", "")]
        [DataRow("--check-plugin", "folder", "more")]
        [DataRow("--other", "--check-plugin", "folder")]
        public void Run_WrongArguments_IsTwo(params string[] arguments)
        {
            Assert.AreEqual(2, Run(arguments));
            Assert.AreEqual(0, _timesHostServicesWereMade);
            StringAssert.StartsWith(_errors.ToString(), "Usage: ");
        }

        public void Dispose()
        {
            _folders.Dispose();
            _output.Dispose();
            _errors.Dispose();
        }

        private IMvcBuilder HostServices()
        {
            _timesHostServicesWereMade++;
            return _mvc;
        }

        private int Run(params string[] arguments)
        {
            return PluginCheckCommand.Run(arguments, new PluginLoader<ISamplePlugin, string, IReadOnlyList<string>>(_host), HostServices, _output, _errors);
        }
    }
}

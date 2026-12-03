using System;
using System.Linq;
using System.Reflection;
using DryIoc;
using DryIoc.Microsoft.DependencyInjection;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Moq;
using NUnit.Framework;
using NzbDrone.Common.Composition;
using NzbDrone.Common.Composition.Extensions;
using NzbDrone.Common.EnvironmentInfo;
using NzbDrone.Common.Instrumentation.Extensions;
using NzbDrone.Common.Options;
using NzbDrone.Core.Datastore;
using NzbDrone.Core.Datastore.Extensions;
using NzbDrone.Core.MediaFiles.TrackImport;
using NzbDrone.Core.MediaFiles.TrackImport.Manual;
using NzbDrone.Core.MediaFiles.TrackImport.Specifications;
using NzbDrone.Core.Parser.Model;
using NzbDrone.SignalR;
using NzbDrone.Test.Common;

namespace NzbDrone.App.Test
{
    // A file of its own, so it doesn't collide with other branches' checks in ContainerFixture
    [TestFixture]
    public class GrabTitleContainerFixture : TestBase
    {
        [TestCase(typeof(IMakeImportDecision), typeof(ImportDecisionMaker))]
        [TestCase(typeof(IManualImportService), typeof(ManualImportService))]
        public void should_build_with_the_constructor_that_takes_history_and_the_track_scorer(Type service, Type implementation)
        {
            var built = BuildServiceProvider().GetRequiredService(service);

            built.Should().BeOfType(implementation);
            implementation.GetField("_historyService", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(built).Should().NotBeNull();
            implementation.GetField("_formatCalculator", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(built).Should().NotBeNull();
        }

        [TestCase(typeof(MoreTracksSpecification), "_upgradeDiskSpecification")]
        public void should_build_album_import_specifications_with_the_constructor_that_takes(Type implementation, string field)
        {
            var built = BuildServiceProvider().GetServices<IImportDecisionEngineSpecification<LocalAlbumRelease>>().Single(x => x.GetType() == implementation);

            implementation.GetField(field, BindingFlags.NonPublic | BindingFlags.Instance).GetValue(built).Should().NotBeNull();
        }

        private static IServiceProvider BuildServiceProvider()
        {
            var container = new Container(rules => rules.WithNzbDroneRules())
                .AutoAddServices(AssemblyLoader.LoadBaseAssemblies())
                .AddNzbDroneLogger()
                .AddDummyDatabase()
                .AddStartupContext(new StartupContext("first", "second"));

            container.RegisterInstance<IHostLifetime>(new Mock<IHostLifetime>().Object);
            container.RegisterInstance<IBroadcastSignalRMessage>(new Mock<IBroadcastSignalRMessage>().Object);
            container.RegisterInstance<IOptions<PostgresOptions>>(new Mock<IOptions<PostgresOptions>>().Object);
            container.RegisterInstance<IOptions<AuthOptions>>(new Mock<IOptions<AuthOptions>>().Object);
            container.RegisterInstance<IOptions<AppOptions>>(new Mock<IOptions<AppOptions>>().Object);
            container.RegisterInstance<IOptions<ServerOptions>>(new Mock<IOptions<ServerOptions>>().Object);
            container.RegisterInstance<IOptions<UpdateOptions>>(new Mock<IOptions<UpdateOptions>>().Object);
            container.RegisterInstance<IOptions<LogOptions>>(new Mock<IOptions<LogOptions>>().Object);

            return container.GetServiceProvider();
        }
    }
}

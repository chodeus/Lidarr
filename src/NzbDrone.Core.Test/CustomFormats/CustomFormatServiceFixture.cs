using System.Collections.Generic;
using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Common.Cache;
using NzbDrone.Core.CustomFormats;
using NzbDrone.Core.Datastore;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.CustomFormats
{
    [TestFixture]
    public class CustomFormatServiceFixture : CoreTest<CustomFormatService>
    {
        [SetUp]
        public void Setup()
        {
            Mocker.SetConstant<ICacheManager>(Mocker.Resolve<CacheManager>());

            Mocker.GetMock<ICustomFormatRepository>()
                .Setup(s => s.All())
                .Returns(new List<CustomFormat> { new CustomFormat("Lossless") { Id = 1 } });
        }

        [Test]
        public void get_by_id_should_return_the_stored_format()
        {
            Subject.GetById(1).Name.Should().Be("Lossless");
        }

        [Test]
        public void get_by_id_should_throw_model_not_found_for_an_id_not_in_the_database()
        {
            Assert.Throws<ModelNotFoundException>(() => Subject.GetById(17))
                .Message.Should().Be("CustomFormat with ID 17 does not exist");
        }
    }
}

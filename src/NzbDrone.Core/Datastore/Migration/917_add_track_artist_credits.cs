using FluentMigrator;
using NzbDrone.Core.Datastore.Migration.Framework;

namespace NzbDrone.Core.Datastore.Migration
{
    [Migration(917)]
    public class add_track_artist_credits : NzbDroneMigrationBase
    {
        protected override void MainDbUpgrade()
        {
            Alter.Table("AlbumArtistCredits")
                .AddColumn("ReleaseId").AsString().Nullable()
                .AddColumn("Tracks").AsString().WithDefaultValue("[]");
        }
    }
}

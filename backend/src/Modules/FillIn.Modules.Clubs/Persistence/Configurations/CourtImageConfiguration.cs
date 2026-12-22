using FillIn.Modules.Clubs.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FillIn.Modules.Clubs.Persistence.Configurations;

internal sealed class CourtImageConfiguration : IEntityTypeConfiguration<CourtImage>
{
    public void Configure(EntityTypeBuilder<CourtImage> image)
    {
        image.ToTable("court_images", t =>
        {
            t.HasCheckConstraint("ck_court_images_size", "size_bytes > 0");
            t.HasCheckConstraint("ck_court_images_content_type", "content_type IN ('image/jpeg', 'image/png', 'image/webp')");
        });

        image.Property(i => i.StorageKey).HasMaxLength(200);
        image.Property(i => i.ContentType).HasMaxLength(30);
        image.HasIndex(i => i.StorageKey).IsUnique();
        image.HasIndex(i => new { i.CourtId, i.Position });
    }
}

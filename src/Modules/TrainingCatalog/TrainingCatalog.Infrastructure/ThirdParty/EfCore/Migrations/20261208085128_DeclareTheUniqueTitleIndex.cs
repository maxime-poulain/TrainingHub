using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TrainingHub.TrainingCatalog.Infrastructure.ThirdParty.EfCore.Migrations;

/// <inheritdoc />
public partial class DeclareTheUniqueTitleIndex : Migration
{
    /// <inheritdoc />
    /// <remarks>
    /// Deliberately empty. The model now declares the unique index on <c>(TrainerId, Title)</c>,
    /// which EF Core 10 could not do over a complex type's member, and the tool answered that by
    /// generating a <c>CreateIndex</c> for <c>IX_Training_TrainerId_Title</c>. Every database
    /// this context has ever migrated already carries that index, created by
    /// <c>AddUniqueTrainingTitlePerTrainer</c> under the same name, over the same columns, and
    /// unique: running the generated statement would fail on all of them. What this migration
    /// carries is the snapshot — the model catching up with the database, not the reverse
    /// (ADR 0099).
    /// </remarks>
    protected override void Up(MigrationBuilder migrationBuilder)
    {
    }

    /// <inheritdoc />
    /// <remarks>
    /// Empty for the same reason: dropping the index here would remove what
    /// <c>AddUniqueTrainingTitlePerTrainer</c> created, and that migration's own <c>Down</c> is
    /// where it is dropped.
    /// </remarks>
    protected override void Down(MigrationBuilder migrationBuilder)
    {
    }
}

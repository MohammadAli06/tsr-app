using Microsoft.EntityFrameworkCore;
using Tsr.Shared.Api;

namespace Tsr.Programmes.Api;

internal sealed class ProgrammesContext(DbContextOptions<ProgrammesContext> options) : TsrDbContext(options, SchemaName)
{
    internal const string SchemaName = "programmes";
    protected override void Configure(ModelBuilder modelBuilder) { }
}

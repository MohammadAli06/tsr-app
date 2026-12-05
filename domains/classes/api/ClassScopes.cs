using Npgsql;
using Tsr.Access.Api;
using Tsr.Shared.Api;

namespace Tsr.Classes.Api;

/// <summary>
/// Supplies access's port from this domain's own tables (PHP PermissionsModel: taught, MCQ-flagged and enrolled classes, all active).
/// Replaces access's default "no classes" (registered in <see cref="ClassesModule.AddClasses"/>).
/// </summary>
internal sealed class ClassScopes(NpgsqlDataSource source) : IClassScopes
{
    private const int MaxClasses = 10000;
    private const int MaxOffered = 500;

    internal sealed record Fact(int Id, int Gender, string? City, string? Country, int? LevelId, string? Code, string? Name);

    internal sealed record TagRow(int ClassId, string Name);

    internal sealed record MembershipRow(int[] Taught, int[] Flagged, int[] Enrolled);

    // One command: access asks this for every signed-in request.
    public async Task<ClassMemberships> MembershipsAsync(int token, CancellationToken ct)
    {
        var rows = await source.ListAsync(
            $"""
                select
                  array(select id from classes.classes where teacher = {token} and status = 'A' order by id) as "Taught",
                  array(select distinct cs.class_id from classes.class_students cs
                        join classes.classes c on c.id = cs.class_id
                        where cs.token_no = {token} and cs.mcq_admin = 1 and cs.removed_at is null and c.status = 'A'
                        order by 1) as "Flagged",
                  array(select distinct cs.class_id from classes.class_students cs
                        join classes.classes c on c.id = cs.class_id
                        where cs.token_no = {token} and cs.status = 'A' and cs.removed_at is null and c.status = 'A'
                        order by 1) as "Enrolled"
                """,
            row => new MembershipRow(row.IntArray("Taught"), row.IntArray("Flagged"), row.IntArray("Enrolled")),
            ct);
        return new ClassMemberships(rows[0].Taught, rows[0].Flagged, rows[0].Enrolled);
    }

    // PHP ClassStudentsModel::getEnrolmentStats: no removed_at filter, no class status filter, no distinct; the MCQ flag counts on any row.
    public async Task<(int ClassCount, bool McqAdmin)> EnrolmentStatsAsync(int token, CancellationToken ct)
    {
        var rows = await source.ListAsync(
            $"""
                select (count(*) filter (where status = 'A'))::int as "ClassCount", coalesce(bool_or(mcq_admin = 1), false) as "McqAdmin"
                from classes.class_students where token_no = {token}
                """,
            row => (row.Int("ClassCount"), row.Bool("McqAdmin")),
            ct);
        return rows[0];
    }

    // One value per MariaDB utf8mb4_unicode_520_ci value (PHP: select distinct ... order by ... limit 500). The collation is in the database, so the grouping is too.
    // The spelling shown is the one of the lowest class id, as stored (MariaDB's DISTINCT keeps the first row it reads).
    public async Task<(IReadOnlyList<string> Cities, IReadOnlyList<string> Countries)> OfferedPlacesAsync(IReadOnlyCollection<int> genders, CancellationToken ct)
    {
        var wanted = genders.ToArray();
        var cities = await source.ListAsync(
            $"""
                select (array_agg(city order by id))[1] as "Value" from classes.classes
                where status = 'A' and coalesce(gender, 0) = any({wanted}) and rtrim(city) <> ''
                group by rtrim(city) collate "geo_ci_ai"
                order by rtrim((array_agg(city order by id))[1]) collate "geo_ci_ai"
                limit {MaxOffered}
                """,
            row => row.Text("Value"),
            ct);
        var countries = await source.ListAsync(
            $"""
                select (array_agg(country order by id))[1] as "Value" from classes.classes
                where status = 'A' and coalesce(gender, 0) = any({wanted}) and rtrim(country) <> ''
                group by rtrim(country) collate "geo_ci_ai"
                order by rtrim((array_agg(country order by id))[1]) collate "geo_ci_ai"
                limit {MaxOffered}
                """,
            row => row.Text("Value"),
            ct);
        return (cities, countries);
    }

    public async Task<ClassFacts?> ActiveClassAsync(int classId, CancellationToken ct)
    {
        var facts = await FactsAsync(classId, ct);
        return facts.Count == 0 ? null : facts[0];
    }

    public Task<IReadOnlyList<ClassFacts>> ActiveClassesAsync(CancellationToken ct) => FactsAsync(null, ct);

    private async Task<IReadOnlyList<ClassFacts>> FactsAsync(int? classId, CancellationToken ct)
    {
        var rows = await source.ListAsync(
            $"""
                select id as "Id", coalesce(gender, 0) as "Gender", city as "City", country as "Country", class_level_id as "LevelId", code as "Code", name as "Name"
                from classes.classes where status = 'A' and ({classId}::int is null or id = {classId}) order by id limit {MaxClasses}
                """,
            row => new Fact(row.Int("Id"), row.Int("Gender"), row.TextOrNull("City"), row.TextOrNull("Country"), row.IntOrNull("LevelId"), row.TextOrNull("Code"), row.TextOrNull("Name")),
            ct);
        var tags = await source.ListAsync(
            $"""
                select ct.class_id as "ClassId", t.name as "Name" from classes.class_tags ct
                join classes.tags t on t.id = ct.tag_id
                where ct.deleted_at is null and t.deleted_at is null and ({classId}::int is null or ct.class_id = {classId})
                order by rtrim(t.name::text) collate "geo_ci_ai" nulls first
                """,
            row => new TagRow(row.Int("ClassId"), row.Text("Name")),
            ct);
        var byClass = tags.ToLookup(t => t.ClassId, t => t.Name);
        return rows.Select(r => new ClassFacts(r.Id, r.Gender, r.City, r.Country, r.LevelId, byClass[r.Id].ToList(), r.Code ?? string.Empty, r.Name ?? string.Empty)).ToList();
    }
}

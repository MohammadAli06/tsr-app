using System.Diagnostics.CodeAnalysis;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Tsr.Access.Api;
using Tsr.Classes.Api.Features.AdminDeactivatedCandidates;
using Tsr.Classes.Api.Features.AdminDeactivatedClasses;
using Tsr.Classes.Api.Features.AdminExtraStudentClaimShare;
using Tsr.Classes.Api.Features.AdminExtraStudentClaimState;
using Tsr.Classes.Api.Features.AdminExtraStudentLink;
using Tsr.Classes.Api.Features.ClaimAccept;
using Tsr.Classes.Api.Features.ClaimInspect;
using Tsr.Classes.Api.Features.AdminExtraStudentLinkPreview;
using Tsr.Classes.Api.Features.AdminMemberEnrol;
using Tsr.Classes.Api.Features.AdminMemberGet;
using Tsr.Classes.Api.Features.AdminSyllabusCreate;
using Tsr.Classes.Api.Features.AdminSyllabusDelete;
using Tsr.Classes.Api.Features.AdminSyllabusList;
using Tsr.Classes.Api.Features.AdminSyllabusUpdate;
using Tsr.Classes.Api.Features.AdminTeachers;
using Tsr.Classes.Api.Features.AdminTeachersImport;
using Tsr.Classes.Api.Features.AdminTeachersTraining;
using Tsr.Classes.Api.Features.AdminTransferClasses;
using Tsr.Classes.Api.Features.AdminTransferHistory;
using Tsr.Classes.Api.Features.AdminTransferSave;
using Tsr.Classes.Api.Features.AdminTransferStudents;
using Tsr.Classes.Api.Features.ChildAttendance;
using Tsr.Classes.Api.Features.ChildClasses;
using Tsr.Classes.Api.Features.ChildPerformance;
using Tsr.Classes.Api.Features.ClassCreate;
using Tsr.Classes.Api.Features.ClassCreateOptions;
using Tsr.Classes.Api.Features.ClassCreateTeachers;
using Tsr.Classes.Api.Features.ClassDeactivate;
using Tsr.Classes.Api.Features.ClassDetail;
using Tsr.Classes.Api.Features.ClassGuide;
using Tsr.Classes.Api.Features.ClassJoin;
using Tsr.Classes.Api.Features.ClassLevels;
using Tsr.Classes.Api.Features.ClassManage;
using Tsr.Classes.Api.Features.ClassSchedule;
using Tsr.Classes.Api.Features.ClassScheduleUpdate;
using Tsr.Classes.Api.Features.ClassSessions;
using Tsr.Classes.Api.Features.ClassStudentAdd;
using Tsr.Classes.Api.Features.ClassStudentAdmin;
using Tsr.Classes.Api.Features.ClassStudentEdit;
using Tsr.Classes.Api.Features.ClassStudentRemove;
using Tsr.Classes.Api.Features.ClassStudentRestore;
using Tsr.Classes.Api.Features.ClassStudentTransfer;
using Tsr.Classes.Api.Features.ClassStudents;
using Tsr.Classes.Api.Features.ClassStudentsBulk;
using Tsr.Classes.Api.Features.ClassStudentsPerformance;
using Tsr.Classes.Api.Features.ClassSyllabusTopics;
using Tsr.Classes.Api.Features.ClassTeachers;
using Tsr.Classes.Api.Features.ClassUpdate;
using Tsr.Classes.Api.Features.ClassesList;
using Tsr.Classes.Api.Features.ConductionCheck;
using Tsr.Classes.Api.Features.ConductionCreate;
using Tsr.Classes.Api.Features.ConductionGet;
using Tsr.Classes.Api.Features.ConductionList;
using Tsr.Classes.Api.Features.ConductionNew;
using Tsr.Classes.Api.Features.ConductionUpdate;
using Tsr.Classes.Api.Features.GuideGet;
using Tsr.Classes.Api.Features.GuideUpdate;
using Tsr.Classes.Api.Features.GuidesList;
using Tsr.Classes.Api.Features.JoinPreview;
using Tsr.Classes.Api.Features.MeGuide;
using Tsr.Classes.Api.Features.MeGuides;
using Tsr.Classes.Api.Features.MyAttendance;
using Tsr.Classes.Api.Features.MyPerformance;
using Tsr.Classes.Api.Features.RegistrationClasses;
using Tsr.Classes.Api.Features.RegistrationPlace;
using Tsr.Classes.Api.Features.ReportClassSessionHistory;
using Tsr.Classes.Api.Features.ReportClassSessionHistoryDownload;
using Tsr.Classes.Api.Features.ReportActiveTeachers;
using Tsr.Classes.Api.Features.ReportActiveTeachersDownload;
using Tsr.Classes.Api.Features.ReportStudentMatrix;
using Tsr.Classes.Api.Features.ReportStudentMatrixDownload;
using Tsr.Classes.Api.Features.ReportClassSessions;
using Tsr.Classes.Api.Features.ReportClassSessionsAll;
using Tsr.Classes.Api.Features.ReportConduction;
using Tsr.Classes.Api.Features.ReportConductionDownload;
using Tsr.Classes.Api.Features.ReportConductionAll;
using Tsr.Classes.Api.Features.ReportSubjectConduction;
using Tsr.Classes.Api.Features.ReportSubjectConductionDownload;
using Tsr.Classes.Api.Features.ReportMcqAdherence;
using Tsr.Classes.Api.Features.ReportMcqAdherenceAll;
using Tsr.Classes.Api.Features.ReportMcqAdherenceClass;
using Tsr.Classes.Api.Features.ReportMcqAdherenceClassDownload;
using Tsr.Classes.Api.Features.ReportMcqSummary;
using Tsr.Classes.Api.Features.ReportMcqSummaryAll;
using Tsr.Classes.Api.Features.ReportMcqSummaryClass;
using Tsr.Classes.Api.Features.ReportMcqSummaryClassDownload;
using Tsr.Classes.Api.Features.ReportPending;
using Tsr.Classes.Api.Features.ReportPendingDownload;
using Tsr.Classes.Api.Features.ReportPendingNudge;
using Tsr.Classes.Api.Features.ReportQuranLeaderboard;
using Tsr.Classes.Api.Features.ReportQuranLeaderboardDownload;
using Tsr.Classes.Api.Features.ReportStudents;
using Tsr.Classes.Api.Features.ReportStudentsDownload;
using Tsr.Classes.Api.Features.ReportSummary;
using Tsr.Classes.Api.Features.ReportSummaryDownload;
using Tsr.Classes.Api.Features.ReportTsr;
using Tsr.Classes.Api.Features.ReportTsrDownload;
using Tsr.Classes.Api.Features.ReportThisWeek;
using Tsr.Classes.Api.Features.ReportThisWeekClass;
using Tsr.Classes.Api.Features.ReportWeekly;
using Tsr.Classes.Api.Features.ReportWeeklyDownload;
using Tsr.Classes.Api.Features.SyllabusLevel;
using Tsr.Classes.Api.Features.SyllabusLevels;
using Tsr.Classes.Api.Features.TeacherDetail;
using Tsr.Shared.Api;

namespace Tsr.Classes.Api;

/// <summary>
/// classes: classes, levels, enrolment, sessions, attendance, teachers, syllabus and guides. Tables and every route of PHP's classes surface, one slice folder each under features/. It supplies access's <c>IClassScopes</c> (ClassScopes.cs) and will supply membership's <c>IClassEnrolments</c>.
/// </summary>
public static class ClassesModule
{
    /// <summary>Other domain modules this one may use (domains/CLAUDE.md rule 7). access (permissions, and the port it supplies), platform (the admin audit command), membership (the accepted-registration command), identity (membership starts only with it registered; the email command), assessment (the extra-student link moves quiz records); other domains are read through their v_* views.</summary>
    public static readonly IReadOnlyList<string> Dependencies = ["access", "platform", "membership", "identity", "notifications", "assessment"];

    /// <summary>Registers only classes' tables, for the one-off migrate job. The API itself starts with <see cref="AddClasses"/>, which does not call this: classes reads and writes through the data source.</summary>
    [RequiresUnreferencedCode("Entity Framework is JIT only: the migrate job.")]
    [RequiresDynamicCode("Entity Framework is JIT only: the migrate job.")]
    public static IServiceCollection AddClassesMigrations(this IServiceCollection services)
    {
        services.AddDomainContext<ClassesContext>(ClassesContext.SchemaName);
        return services;
    }

    public static IServiceCollection AddClasses(this IServiceCollection services)
    {
        services.AddTsrDataSource();
        services.Replace(ServiceDescriptor.Scoped<IClassScopes, ClassScopes>());
        services.TryAddSingleton<MemberRateLimit>();
        return services;
    }

    public static IEndpointRouteBuilder MapClasses(this IEndpointRouteBuilder routes)
    {
        routes.MapClassLevels();
        routes.MapGuidesList();
        routes.MapGuideGet();
        routes.MapGuideUpdate();
        routes.MapClassGuide();
        routes.MapMeGuides();
        routes.MapMeGuide();
        routes.MapSyllabusLevels();
        routes.MapSyllabusLevel();
        routes.MapClassSyllabusTopics();
        routes.MapClassSessions();
        routes.MapMyAttendance();
        routes.MapMyPerformance();
        routes.MapChildClasses();
        routes.MapChildAttendance();
        routes.MapChildPerformance();
        routes.MapClassesList();
        routes.MapClassDetail();
        routes.MapClassStudents();
        routes.MapClassTeachers();
        routes.MapClassSchedule();
        routes.MapClassCreateOptions();
        routes.MapClassCreateTeachers();
        routes.MapClassManage();
        routes.MapClassCreate();
        routes.MapClassUpdate();
        routes.MapClassScheduleUpdate();
        routes.MapClassStudentAdmin();
        routes.MapClassStudentAdd();
        routes.MapClassJoin();
        routes.MapRegistrationClasses();
        routes.MapRegistrationPlace();
        routes.MapJoinPreview();
        routes.MapClassStudentTransfer();
        routes.MapClassStudentEdit();
        routes.MapClassStudentsBulk();
        routes.MapClassDeactivate();
        routes.MapClassStudentRemove();
        routes.MapClassStudentRestore();
        routes.MapClassStudentsPerformance();
        routes.MapTeacherDetail();
        routes.MapConductionList();
        routes.MapConductionCheck();
        routes.MapConductionNew();
        routes.MapConductionGet();
        routes.MapConductionCreate();
        routes.MapConductionUpdate();
        routes.MapAdminSyllabusList();
        routes.MapAdminSyllabusCreate();
        routes.MapAdminSyllabusUpdate();
        routes.MapAdminSyllabusDelete();
        routes.MapAdminTransferClasses();
        routes.MapAdminTransferStudents();
        routes.MapAdminTransferHistory();
        routes.MapAdminDeactivatedCandidates();
        routes.MapAdminDeactivatedClasses();
        routes.MapAdminTeachers();
        routes.MapAdminTeachersTraining();
        routes.MapAdminTeachersImport();
        routes.MapAdminTransferSave();
        routes.MapAdminMemberGet();
        routes.MapAdminMemberEnrol();
        routes.MapAdminExtraStudentLinkPreview();
        routes.MapAdminExtraStudentLink();
        routes.MapAdminExtraStudentClaimShare();
        routes.MapAdminExtraStudentClaimState();
        routes.MapClaimInspect();
        routes.MapClaimAccept();
        routes.MapReportConduction();
        routes.MapReportConductionDownload();
        routes.MapReportConductionAll();
        routes.MapReportWeekly();
        routes.MapReportWeeklyDownload();
        routes.MapReportSummary();
        routes.MapReportSummaryDownload();
        routes.MapReportMcqSummary();
        routes.MapReportMcqSummaryAll();
        routes.MapReportMcqSummaryClass();
        routes.MapReportMcqSummaryClassDownload();
        routes.MapReportMcqAdherence();
        routes.MapReportMcqAdherenceAll();
        routes.MapReportMcqAdherenceClass();
        routes.MapReportMcqAdherenceClassDownload();
        routes.MapReportPending();
        routes.MapReportPendingDownload();
        routes.MapReportPendingNudge();
        routes.MapReportTsr();
        routes.MapReportTsrDownload();
        routes.MapReportQuranLeaderboard();
        routes.MapReportQuranLeaderboardDownload();
        routes.MapReportStudents();
        routes.MapReportStudentsDownload();
        routes.MapReportThisWeek();
        routes.MapReportThisWeekClass();
        routes.MapReportSubjectConduction();
        routes.MapReportSubjectConductionDownload();
        routes.MapReportActiveTeachers();
        routes.MapReportActiveTeachersDownload();
        routes.MapReportStudentMatrix();
        routes.MapReportStudentMatrixDownload();
        routes.MapReportClassSessions();
        routes.MapReportClassSessionsAll();
        routes.MapReportClassSessionHistory();
        routes.MapReportClassSessionHistoryDownload();
        return routes;
    }
}

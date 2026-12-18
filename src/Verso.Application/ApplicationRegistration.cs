using Microsoft.Extensions.DependencyInjection;
using Verso.Application.Accounts;
using Verso.Application.Activity;
using Verso.Application.Libraries;
using Verso.Application.Tags;
using Verso.Application.Attention;
using Verso.Application.Books;
using Verso.Application.Covers;
using Verso.Application.Lookup;
using Verso.Application.Summary;
using Verso.Application.Trash;

namespace Verso.Application;

public static class ApplicationRegistration
{
    /// <summary>Registers the use cases. Each is a small class with a HandleAsync method, resolved per request.</summary>
    public static IServiceCollection AddVersoApplication(this IServiceCollection services, Func<IServiceProvider, Uri> appBaseUrl)
    {
        services.AddSingleton(provider => new AppUrls(appBaseUrl(provider)));
        services.AddScoped<BootstrapAdmin>();
        services.AddScoped<CreateInvitation>();
        services.AddScoped<ListInvitations>();
        services.AddScoped<RevokeInvitation>();
        services.AddScoped<ReinviteUser>();
        services.AddScoped<CheckInvitation>();
        services.AddScoped<AcceptInvitation>();
        services.AddScoped<ListUsers>();
        services.AddScoped<DisableUser>();
        services.AddScoped<ChangeUserRole>();
        services.AddScoped<ListLibraries>();
        services.AddScoped<ListAdminTags>();
        services.AddScoped<RenameTag>();
        services.AddScoped<MergeTags>();
        services.AddScoped<DeleteTag>();
        services.AddScoped<CreateLibrary>();
        services.AddScoped<RenameLibrary>();
        services.AddScoped<DeleteLibrary>();
        services.AddScoped<MoveUserToLibrary>();
        services.AddScoped<EnableUser>();

        services.AddScoped<EditionWriter>();
        services.AddScoped<TagResolver>();
        services.AddScoped<GetCopy>();
        services.AddScoped<ListCopies>();
        services.AddScoped<CreateCopy>();
        services.AddScoped<CreateCopiesBatch>();
        services.AddScoped<UpdateCopy>();
        services.AddScoped<DeleteCopy>();
        services.AddScoped<ListTrash>();
        services.AddScoped<RestoreCopy>();
        services.AddScoped<DeleteCopyForever>();
        services.AddScoped<EmptyTrash>();
        services.AddScoped<Purge>();
        services.AddScoped<PurgeExpiredTrash>();
        services.AddScoped<ListActivity>();
        services.AddScoped<PurgeOldActivity>();
        services.AddScoped<GetAttentionCounts>();
        services.AddScoped<GetAttentionCheck>();
        services.AddScoped<DuplicateGroups>();
        services.AddScoped<DismissDuplicates>();
        services.AddScoped<UndoDuplicateDismissal>();
        services.AddScoped<ListTags>();
        services.AddScoped<GetFacets>();
        services.AddScoped<GetSummary>();
        services.AddScoped<ExportCopies>();
        services.AddScoped<GetEdition>();
        services.AddScoped<CreateEdition>();
        services.AddScoped<UpdateEdition>();

        services.AddScoped<CoverImages>();
        services.AddScoped<GetCover>();
        services.AddScoped<SetCopyCover>();
        services.AddScoped<RemoveCopyCover>();
        services.AddScoped<SetCopySignatureImage>();
        services.AddScoped<RemoveCopySignatureImage>();
        services.AddScoped<CoverResolver>();
        services.AddScoped<ResolveEditionCover>();
        services.AddScoped<RefreshEditionCover>();
        services.AddScoped<FindMissingCovers>();
        services.AddScoped<RequeuePendingCovers>();

        services.AddSingleton<LookupMissCache>();
        services.AddScoped<LookupIsbn>();
        return services;
    }
}

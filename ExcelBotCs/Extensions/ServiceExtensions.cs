using Discord;
using Discord.WebSocket;
using ExcelBotCs.Database;
using ExcelBotCs.Database.Interfaces;
using ExcelBotCs.Discord;
using ExcelBotCs.Services;
using ExcelBotCs.Services.API;
using ExcelBotCs.Services.API.Interfaces;
using ExcelBotCs.Services.FFLogs;
using ExcelBotCs.Services.Lottery;
using ExcelBotCs.Services.Lottery.Interfaces;
using ExcelBotCs.Services.Minecraft;

namespace ExcelBotCs.Extensions;

public static class ServiceExtensions
{
    public static void AddDatabaseRepositories(this IServiceCollection services)
    {
        services.AddSingleton<IEventRepository, EventRepository>();
        services.AddSingleton<IFcMemberRepository, FcMemberRepository>();
        services.AddSingleton<IBossRepository, BossRepository>();
        services.AddSingleton<IFightRepository, FightRepository>();
        services.AddSingleton<IResourceRepository, ResourceRepository>();
        services.AddSingleton<IMemberRepository, MemberRepository>();
        services.AddSingleton<IMemberRoleRepository, MemberRoleRepository>();
        services.AddSingleton<IFFLogsImportLogRepository, FFLogsImportLogRepository>();
        services.AddSingleton<ILodestoneDutyRepository, LodestoneDutyRepository>();
        services.AddSingleton<IRaidplanRepository, RaidplanRepository>();
        services.AddSingleton<ILotteryGuessRepository, LotteryGuessRepository>();
        services.AddSingleton<IExtraLotteryGuessRepository, ExtraLotteryGuessRepository>();
        services.AddSingleton<ILotteryResultRepository, LotteryResultRepository>();
        services.AddIndexedRepository<ILotteryRoundRepository, LotteryRoundRepository>();
        services.AddIndexedRepository<ILotteryEntryRepository, LotteryEntryRepository>();
        services.AddIndexedRepository<ILotteryWinnerRepository, LotteryWinnerRepository>();
        services.AddIndexedRepository<ILotteryPotLedgerRepository, LotteryPotLedgerRepository>();
        services.AddIndexedRepository<ILotteryReminderOptinRepository, LotteryReminderOptinRepository>();
        services.AddIndexedRepository<ILotteryAwardRepository, LotteryAwardRepository>();
        services.AddIndexedRepository<ILotteryPrizePoolRepository, LotteryPrizePoolRepository>();
        services.AddIndexedRepository<ILotterySettingsRepository, LotterySettingsRepository>();
        services.AddIndexedRepository<ILotterySettingsHistoryRepository, LotterySettingsHistoryRepository>();
        services.AddSingleton<IEventDetailsRepository, EventDetailsRepository>();
        services.AddSingleton<IEventTemplateRepository, EventTemplateRepository>();
    }

    /// <summary>
    ///     Registers a repository under its interface and as an <see cref="IIndexedRepository" />, one instance for both,
    ///     so the index migration covers it without being edited.
    /// </summary>
    private static void AddIndexedRepository<TService, TImplementation>(this IServiceCollection services)
        where TService : class, IIndexedRepository
        where TImplementation : class, TService
    {
        services.AddSingleton<TImplementation>();
        services.AddSingleton<TService>(provider => provider.GetRequiredService<TImplementation>());
        services.AddSingleton<IIndexedRepository>(provider => provider.GetRequiredService<TImplementation>());
    }

    public static void AddApiServices(this IServiceCollection services)
    {
        services.AddSingleton<IEventService, EventService>();
        services.AddSingleton<IFcMemberService, FcMemberService>();
        services.AddSingleton<IBossService, BossService>();
        services.AddSingleton<IFightService, FightService>();
        services.AddSingleton<IResourceService, ResourceService>();
        services.AddSingleton<IMemberService, MemberService>();
        services.AddSingleton<IMemberRoleService, MemberRoleService>();
        services.AddSingleton<ILodestoneDutyService, LodestoneDutyService>();
        services.AddSingleton<IRaidplanService, RaidplanService>();
        services.AddSingleton<IEventTemplateService, EventTemplateService>();
    }

    public static void AddDomainServices(this IServiceCollection services)
    {
        services.AddSingleton<IICalService, ICalService>();

        // Lottery data maintenance: the index migration and the one-time lottery_results backfill (§6, §12).
        services.AddSingleton<IRepositoryIndexInitializer, RepositoryIndexInitializer>();
        services.AddSingleton<ILotteryArchiveBackfillService, LotteryArchiveBackfillService>();

        // Lottery settings precedence, validation and the settings audit trail (§7).
        services.AddSingleton<ILotterySettingsService, LotterySettingsService>();

        // Lottery startup guard (§5.10): bad or missing config degrades the scheduler and raises one alert.
        services.AddSingleton<ILotteryStartupCheck, LotteryStartupCheck>();
        services.AddSingleton<LotteryStartupCheckService>();
        services.AddHostedService(provider => provider.GetRequiredService<LotteryStartupCheckService>());

        // Lottery round engine (§5.1, §5.3, §5.10): the clock, the schedule, the pot and the announcement seam.
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<ILotteryNumberGenerator, PrngLotteryNumberGenerator>();
        services.AddSingleton<ILotteryPotLedgerService, LotteryPotLedgerService>();
        services.AddSingleton<ILotteryScheduleProvider, LotteryScheduleProvider>();
        services.AddSingleton<ILotteryAlertService, LotteryAlertService>();
        services.AddSingleton<ILotteryAnnouncementPublisher, LotteryAnnouncementPublisher>();
        services.AddSingleton<ILotteryAnnouncementPreviewer, LotteryAnnouncementPreviewer>();
        services.AddSingleton<ILotteryPrizeAwarder, LotteryPrizeAwarder>();
        services.AddSingleton<ILotteryRoundRunner, LotteryRoundRunner>();

        // The admin page's read models and audited mutations (#114). It composes the engine above, so the admin API
        // never re-implements a money, prize or state-machine rule.
        services.AddSingleton<ILotteryAdminService, LotteryAdminService>();

        // The reminder opt-in, audience and post (§5.7). Registering it here is what makes the scheduler's reminder
        // tick, the slash commands and the member API resolve in production.
        services.AddSingleton<ILotteryReminderService, LotteryReminderService>();

        // The member history timeline (§5.8): a read-only view over winners, the pot ledger and member avatars.
        services.AddSingleton<ILotteryHistoryService, LotteryHistoryService>();

        // The in-process scheduler. It is a singleton as well as a hosted service so tests and the admin page can
        // reach TickOnceAsync; removing the IHostedService registrations leaves the singleton intact.
        services.AddSingleton<LotteryBackgroundService>();
        services.AddHostedService(provider => provider.GetRequiredService<LotteryBackgroundService>());
    }

    public static void AddDiscordClient(this IServiceCollection services)
    {
        var config = new DiscordSocketConfig()
        {
            GatewayIntents = GatewayIntents.AllUnprivileged | GatewayIntents.MessageContent |
                             GatewayIntents.GuildMembers | GatewayIntents.GuildPresences,
            AlwaysDownloadUsers = true,
            MessageCacheSize = 200
        };

        services.AddSingleton(config)
            .AddSingleton<DiscordSocketClient>()
            .AddSingleton<IDiscordBotClient, DiscordClient>()
            .ActivateSingleton<IDiscordBotClient>();
    }

    public static void AddFFLogsServices(this IServiceCollection services)
    {
        // Add HttpClient for FFLogs API calls
        services.AddHttpClient();

        // FFLogs Services
        services.AddSingleton<FFLogsAuthService>();
        services.AddSingleton<FFLogsGraphQLService>();
        services.AddSingleton<FFLogsSyncService>();
    }

    public static void AddMinecraftServices(this IServiceCollection services)
    {
        services.AddSingleton<IMinecraftRconService, MinecraftRconService>();
    }

}
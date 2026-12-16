using Hangfire;
using Hangfire.PostgreSql;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using ShopHub.Application.Abstractions;
using ShopHub.Application.Features.Finance;
using ShopHub.Infrastructure.Configuration;
using ShopHub.Infrastructure.Health;
using ShopHub.Infrastructure.Identity;
using ShopHub.Infrastructure.Notifications;
using ShopHub.Infrastructure.Seed;
using ShopHub.Infrastructure.Jobs;
using ShopHub.Infrastructure.Media;
using ShopHub.Infrastructure.Search;
using ShopHub.Infrastructure.Outbox;
using ShopHub.Infrastructure.Persistence;
using ShopHub.Infrastructure.Persistence.Interceptors;
using ShopHub.Infrastructure.Services;
using StackExchange.Redis;

namespace ShopHub.Infrastructure;

public static class DependencyInjection
{
    // Stateless: one instance for every context
    private static readonly UtcTimesInterceptor UtcTimes = new();

    public const string ReadyTag = "ready";

    public static IServiceCollection AddInfrastructure(this IServiceCollection services, ShopHubSettings settings)
    {
        services.AddSingleton(settings);
        services.AddSingleton<IClock, SystemClock>();

        services.AddScoped<AuditSaveChangesInterceptor>();
        services.AddSingleton<SearchSyncInterceptor>();
        services.AddScoped<OutboxInterceptor>();
        services.AddDbContext<ShopHubDbContext>((sp, options) => options
            .UseNpgsql(settings.DbConnectionString, npgsql =>
                npgsql.MigrationsHistoryTable("__ef_migrations_history", "sys"))
            .UseSnakeCaseNamingConvention()
            // L300: an unordered Skip / Take picks arbitrary rows — a capped batch job can then pick the same ones every run
            .ConfigureWarnings(w =>
            {
                if (settings.StrictQueries) w.Throw(Microsoft.EntityFrameworkCore.Diagnostics.CoreEventId.RowLimitingOperationWithoutOrderByWarning);
            })
            // UtcTimesInterceptor first: the audit row and the search sync see the stored (UTC) values (L287)
            .AddInterceptors(UtcTimes, sp.GetRequiredService<AuditSaveChangesInterceptor>(), sp.GetRequiredService<SearchSyncInterceptor>(),
                sp.GetRequiredService<OutboxInterceptor>()));
        services.AddScoped<IApplicationDbContext>(sp => sp.GetRequiredService<ShopHubDbContext>());

        services.AddSingleton<ISystemParameters, CachedSystemParameters>();
        services.AddScoped<IOutbox, EfOutbox>();

        // Redis: do not crash the API when Redis is briefly unavailable; readiness reports it instead
        var redisOptions = ConfigurationOptions.Parse(settings.RedisUrl);
        redisOptions.AbortOnConnectFail = false;
        services.AddSingleton<IConnectionMultiplexer>(_ => ConnectionMultiplexer.Connect(redisOptions));
        services.AddHostedService<ParameterChangeSubscriber>();

        services.AddScoped<IOutboxHandler, SystemParameterChangedHandler>();
        services.AddScoped<IOutboxHandler, SmsOutboxHandler>();
        services.AddScoped<IOutboxHandler, EmailOutboxHandler>();
        services.AddScoped<IOutboxHandler, CampaignDeliverHandler>();
        services.AddScoped<IOutboxHandler, SessionsChangedHandler>();
        services.AddSingleton<ImmediateOutboxDispatcher>();
        services.AddSingleton<IOutboxSignal>(sp => sp.GetRequiredService<ImmediateOutboxDispatcher>());
        services.AddHostedService(sp => sp.GetRequiredService<ImmediateOutboxDispatcher>());
        services.AddScoped<IEmailSender, SmtpEmailSender>();
        // Upper bound only: the request timeout itself is SMS.REQUEST_TIMEOUT_SECONDS (1–60 s, SmsSendSettings)
        services.AddHttpClient(EsmsSmsSender.HttpClientName, c => c.Timeout = TimeSpan.FromSeconds(65));
        services.AddHttpClient(SpeedSmsSender.HttpClientName, c => c.Timeout = TimeSpan.FromSeconds(65));
        services.AddScoped<SmsSendContext>();
        services.TryAddSingleton<ISmsMonitorFeed, NullSmsMonitorFeed>();
        // SPEC 7.2: every provider sits behind TrackedSmsSender, which logs each message for the SMS monitor
        services.AddScoped<ISmsSender>(sp => ActivatorUtilities.CreateInstance<TrackedSmsSender>(sp, (ISmsSender)(settings.SmsProvider switch
        {
            "simulated" => ActivatorUtilities.CreateInstance<SimulatedSmsSender>(sp),
            "esms" => ActivatorUtilities.CreateInstance<EsmsSmsSender>(sp,
                settings.Providers.Esms ?? throw new InvalidOperationException("SH_SMS_PROVIDER=esms cần SH_ESMS_BRANDNAME (khoá nhập ở màn hình Khoá bí mật hoặc SH_ESMS_API_KEY / SH_ESMS_SECRET_KEY).")),
            "speedsms" => ActivatorUtilities.CreateInstance<SpeedSmsSender>(sp,
                settings.Providers.SpeedSms ?? throw new InvalidOperationException("SH_SMS_PROVIDER=speedsms cần SH_SPEEDSMS_BRANDNAME (khoá nhập ở màn hình Khoá bí mật hoặc SH_SPEEDSMS_ACCESS_TOKEN).")),
            _ => throw new InvalidOperationException($"Nhà cung cấp SMS '{settings.SmsProvider}' chưa được hỗ trợ."),
        }), settings.SmsProvider, settings.SmsProvider == "simulated"));
        services.AddHostedService<SessionsChangedSubscriber>();
        services.AddScoped<IOutboxHandler, ShopEventHandler>();
        // HSMT 3.2.6 (Phase 17 item 40): live events for the admin console
        services.TryAddSingleton<IAdminFeed, NullAdminFeed>();
        services.AddScoped<IOutboxHandler, AdminOrderFeedHandler>();
        services.AddScoped<IOutboxHandler, AdminShopFeedHandler>();
        services.AddScoped<IOutboxHandler, ProductEventHandler>();

        // Media & catalog
        services.AddSingleton<MinioObjectStorage>();
        services.AddSingleton<IObjectStorage>(sp => sp.GetRequiredService<MinioObjectStorage>());
        services.AddScoped<EvidenceRelocation>();
        services.AddSingleton<Ops.IDatabaseDumper, Ops.PgDumpDumper>();
        services.AddScoped<Ops.BackupService>();
        services.AddScoped<Ops.HandoverExportService>();
        services.AddScoped<Ops.HandoverExportJob>();
        services.AddScoped<Ops.BackupJob>();
        services.AddScoped<Ops.DemoSalesBoost>();
        services.AddScoped<Ops.DemoSalesBoostJob>();
        services.AddScoped<Application.Features.Admin.ILaunchChecklist, Ops.LaunchChecklistService>();
        services.AddSingleton<IImageProcessor, SkiaImageProcessor>();
        services.AddSingleton<IVideoInspector, Mp4VideoInspector>();
        services.AddSingleton<Application.Abstractions.IHtmlSanitizer, HtmlSanitizerAdapter>();
        services.AddSingleton<IDataEncryptor, AesGcmDataEncryptor>();
        services.AddScoped<CatalogSeeder>();
        services.AddScoped<ProductGenerator>();

        // Search (Meilisearch with PostgreSQL fallback) and denormalised counters
        services.AddHttpClient<MeiliClient>();
        services.AddScoped<MeiliProductSearch>();
        services.AddScoped<PostgresProductSearch>();
        services.AddScoped<IProductSearch, ResilientProductSearch>();
        services.AddScoped<MeiliSearchIndexer>();
        services.AddScoped<ISearchIndexer>(sp => sp.GetRequiredService<MeiliSearchIndexer>());
        services.AddScoped<SqlCounterRecomputer>();
        services.AddScoped<ICounterRecomputer>(sp => sp.GetRequiredService<SqlCounterRecomputer>());
        services.AddScoped<IOutboxHandler, SearchSyncProductsHandler>();
        // Spec 7.3 image search: HTTP client of the Python service, index kept in step via Hangfire
        services.AddHttpClient<Application.Features.Storefront.IImageSearch, ImageSearch.ImageSearchClient>(c => c.Timeout = TimeSpan.FromSeconds(30));
        services.AddScoped<Application.Features.Storefront.ImageIndexSync>();
        services.AddScoped<ImageSearch.ImageIndexJob>();
        services.AddScoped<Application.Features.Storefront.IImageIndexQueue, ImageSearch.HangfireImageIndexQueue>();
        services.AddScoped<IOutboxHandler, ImageSearch.ImageIndexSyncHandler>();
        services.AddScoped<IOutboxHandler, SearchSyncShopHandler>();
        services.AddScoped<IOutboxHandler, SearchSyncSkusHandler>();
        services.AddScoped<IOutboxHandler, SearchReindexAllHandler>();
        services.AddScoped<PriceIndexJob>();

        // Identity
        services.AddSingleton<IPasswordHasher, Pbkdf2PasswordHasher>();
        services.AddSingleton<ShopHub.Application.Features.Admin.IAdminIpAllowList, AdminIpAllowList>();
        services.AddSingleton<IUnknownLoginCounter, RedisUnknownLoginCounter>();
        services.AddSingleton<IVisitCounter, Engage.RedisVisitCounter>();
        services.AddSingleton<ITwoFactorChallengeStore, RedisTwoFactorChallengeStore>();
        services.AddSingleton<Application.Features.Admin.IEnvironmentSecrets, EnvironmentSecrets>();
        services.AddSingleton<ISecretStore, SecretStore>();
        services.AddHttpClient(CaptchaVerifier.HttpClientName, c => c.Timeout = TimeSpan.FromSeconds(5));
        services.AddSingleton<ICaptchaVerifier, CaptchaVerifier>();
        services.AddSingleton<ISecretGenerator, SecretGenerator>();
        services.AddSingleton<IAccessTokenIssuer, JwtAccessTokenIssuer>();
        services.AddSingleton<ISessionValidator, CachedSessionValidator>();
        services.AddSingleton<ISessionActivity, SessionActivityTracker>();
        services.AddScoped<IdentitySeeder>();
        services.AddScoped<OutboxDispatcher>();
        services.AddScoped<OutboxContext>();
        services.AddScoped<OutboxCleanupJob>();

        // Commerce: carriers and payment gateways behind interfaces; the real ones are on only when their keys are set
        services.AddScoped<Commerce.SimulatedCarrier>();
        services.AddScoped<ICarrier>(sp => sp.GetRequiredService<Commerce.SimulatedCarrier>());
        AddRealProviders(services, settings.Providers);
        services.AddScoped<Commerce.CarrierSimulator>();
        services.AddScoped<Seed.OrderSampleSeeder>();
        services.AddScoped<Seed.SampleActivitySeeder>();
        services.AddScoped<Seed.UnionDemoSeeder>();
        services.AddScoped<IOutboxHandler, OrderEventHandler>();
        services.AddScoped<IOutboxHandler, NotificationDeliveryHandler>();
        // Push: FCM HTTP v1 when the service-account key is set, else the simulated sender (logs only)
        if (settings.Providers.Fcm is { } fcm)
        {
            services.AddSingleton(fcm);
            services.AddHttpClient(FcmAccessTokens.HttpClientName, c => c.Timeout = TimeSpan.FromSeconds(10));
            services.AddSingleton<FcmAccessTokens>();
            services.AddScoped<IPushSender, FcmPushSender>();
        }
        else
            services.AddScoped<IPushSender, SimulatedPushSender>();
        services.AddScoped<Jobs.RemindersJob>();
        services.AddScoped<Jobs.CartCleanupJob>();
        services.AddScoped<Jobs.AuditRetentionJob>();
        services.AddScoped<Jobs.BreakGlassExpiryJob>();
        services.AddScoped<Jobs.VisitFlushJob>();
        services.AddScoped<Jobs.CarrierSyncJob>();
        services.AddScoped<Jobs.OrderAutomationJob>();
        services.AddScoped<Jobs.CarrierSimulatorJob>();
        services.AddScoped<Commerce.SimulatedGateway>();
        if (settings.PaymentSimulated)
        {
            services.AddScoped<IPaymentGateway>(sp => sp.GetRequiredService<Commerce.SimulatedGateway>());
            services.AddScoped<Commerce.SimulatedGatewayDesk>();
        }
        services.AddScoped<IPaymentGatewayRegistry, Commerce.PaymentGatewayRegistry>();
        services.AddScoped<Jobs.PaymentExpiryJob>();
        services.AddScoped<CommerceSeeder>();

        // Finance: ledger sync on order events, simulated bank payouts, release and ledger-check jobs
        services.AddScoped<IOutboxHandler, Finance.FinanceOrderEventHandler>();
        services.AddScoped<IBankPayout, Finance.SimulatedBankPayout>();
        services.AddScoped<Finance.SettlementJob>();
        services.AddScoped<Finance.LedgerCheckJob>();
        services.AddScoped<FinanceSeeder>();
        services.AddScoped<MasterDataSeeder>();
        services.AddScoped<IProviderStatements, Finance.SimulatedProviderStatements>();

        // Marketing: Flash Sale quota counters on Redis, reconciled from PostgreSQL
        services.AddScoped<IFlashSaleCounter, Marketing.RedisFlashSaleCounter>();
        services.AddScoped<Marketing.FlashReconcileJob>();
        services.AddScoped<Marketing.FlashAutoOpenJob>();
        services.AddScoped<IOutboxHandler, Marketing.CashbackOrderEventHandler>();
        services.AddScoped<Marketing.CoinExpiryJob>();
        services.AddScoped<MarketingSeeder>();
        services.AddScoped<ContentSeeder>();
        services.AddScoped<Persistence.BirthDateBackfill>();
        services.AddScoped<PerfSeeder>();
        services.AddScoped<PerfMemberSeeder>();
        services.AddScoped<LoadUserSeeder>();

        services.AddHangfire(cfg => cfg
            .SetDataCompatibilityLevel(CompatibilityLevel.Version_180)
            .UseSimpleAssemblyNameTypeSerializer()
            .UseRecommendedSerializerSettings()
            .UsePostgreSqlStorage(o => o.UseNpgsqlConnection(settings.DbConnectionString), new PostgreSqlStorageOptions
            {
                SchemaName = "hangfire",
                PrepareSchemaIfNecessary = true,
                // A worker that dies mid-job releases it after this timeout (no stuck "processing" jobs)
                InvisibilityTimeout = TimeSpan.FromMinutes(30),
            }));
        if (settings.JobsEnabled)
        {
            services.AddHangfireServer(o =>
            {
                o.ServerName = $"shophub-{Environment.MachineName}";
                o.Queues = ["default"];
            });
            // Image-search index calls: slow when the service hangs, so they never take the workers of time-critical jobs
            services.AddHangfireServer(o =>
            {
                o.ServerName = $"shophub-images-{Environment.MachineName}";
                o.Queues = [ImageSearch.ImageIndexJob.QueueName];
                o.WorkerCount = 2;
            });
        }
        services.AddScoped<IJobScheduler, HangfireJobScheduler>();
        services.AddScoped<IBackgroundTasks, HangfireBackgroundTasks>();
        services.AddScoped<Application.Features.Members.IImportJobQueue, Members.HangfireImportJobQueue>();
        services.AddScoped<Application.Features.Members.IMemberImporter, Members.MemberImporter>();
        services.AddScoped<BulkTaskJob>();
        services.AddHttpClient(Media.RemoteImageFetcher.HttpClientName, c =>
            {
                c.Timeout = TimeSpan.FromSeconds(10);
                c.DefaultRequestHeaders.UserAgent.ParseAdd("ShopHub-ImageImport/1.0");
            })
            .ConfigurePrimaryHttpMessageHandler(Media.RemoteImageFetcher.CreateHandler);
        services.AddScoped<IRemoteImageFetcher, Media.RemoteImageFetcher>();
        services.AddHttpClient(Identity.GoogleTokenVerifier.HttpClientName, c => c.Timeout = TimeSpan.FromSeconds(5));
        services.AddScoped<IGoogleTokenVerifier, Identity.GoogleTokenVerifier>();

        services.AddHttpClient("health", c => c.Timeout = TimeSpan.FromSeconds(3));
        // HSMT 3.1 "Nhật ký hệ thống": database / server log search through Loki
        services.AddHttpClient(Logging.LokiLogStore.HttpClientName, c => c.Timeout = TimeSpan.FromSeconds(15));
        services.AddScoped<Application.Features.Admin.ILogStore, Logging.LokiLogStore>();
        services.AddHealthChecks()
            .AddNpgSql(settings.DbConnectionString, name: "postgres", tags: [ReadyTag])
            .AddRedis(sp => sp.GetRequiredService<IConnectionMultiplexer>(), name: "redis", tags: [ReadyTag])
            .AddTypeActivatedCheck<HttpEndpointHealthCheck>("minio", null, [ReadyTag],
                $"http://{settings.MinioEndpoint}/minio/health/ready")
            .AddTypeActivatedCheck<HttpEndpointHealthCheck>("meilisearch", null, [ReadyTag],
                $"{settings.MeiliUrl.TrimEnd('/')}/health");

        return services;
    }

    /// <summary>VNPay / MoMo / ZaloPay / GHN / GHTK (sandbox or production endpoints), each working only when its keys are configured.</summary>
    private static void AddRealProviders(IServiceCollection services, ProviderSettings p)
    {
        services.AddSingleton(p);
        services.AddMemoryCache();
        services.AddScoped<Commerce.Providers.DivisionNameResolver>();
        // Payment gateways are always registered; each one takes payments only once its keys are set ("Khoá bí mật" or .env, ATTT 4.4)
        services.AddScoped<Commerce.Providers.PaymentGatewayKeys>();
        services.AddHttpClient(Commerce.Providers.VnPayGateway.HttpClientName, c => c.Timeout = TimeSpan.FromSeconds(20));
        services.AddScoped<IPaymentGateway, Commerce.Providers.KeyedVnPayGateway>();
        services.AddHttpClient(Commerce.Providers.MoMoGateway.HttpClientName, c => c.Timeout = TimeSpan.FromSeconds(30));
        services.AddScoped<IPaymentGateway, Commerce.Providers.KeyedMoMoGateway>();
        services.AddHttpClient(Commerce.Providers.ZaloPayGateway.HttpClientName, c => c.Timeout = TimeSpan.FromSeconds(30));
        services.AddScoped<IPaymentGateway, Commerce.Providers.KeyedZaloPayGateway>();
        if (p.Ghn is { } ghn)
        {
            services.AddSingleton(ghn);
            services.AddHttpClient(Commerce.Providers.GhnCarrier.HttpClientName, c => c.Timeout = TimeSpan.FromSeconds(15));
            services.AddScoped<ICarrier, Commerce.Providers.GhnCarrier>();
        }
        if (p.Ghtk is { } ghtk)
        {
            services.AddSingleton(ghtk);
            services.AddHttpClient(Commerce.Providers.GhtkCarrier.HttpClientName, c => c.Timeout = TimeSpan.FromSeconds(15));
            services.AddScoped<ICarrier, Commerce.Providers.GhtkCarrier>();
        }
    }
}

namespace NoClue.Api.Agents;

// Agents track: LLM client, agent loop, analysis runner, section assistant.
public static class AgentServices
{
    public static IServiceCollection AddAgentServices(this IServiceCollection services, IConfiguration config)
    {
        var options = new LlmOptions();
        config.GetSection("Llm").Bind(options);
        services.AddSingleton(options);
        services.AddHttpClient(LlmClient.HttpClientName, c => c.Timeout = TimeSpan.FromSeconds(180));
        services.AddSingleton<ILlmClient, LlmClient>();
        services.AddSingleton<EventWriter>();
        services.AddSingleton<AnalysisRunner>();
        services.AddSingleton<AnswerReviewer>();
        services.AddScoped<AgentLoop>();
        services.AddScoped<SectionDrafter>();
        services.AddScoped<RfpBriefer>();
        services.AddScoped<OutlinePlanner>();
        services.AddSingleton<OutlineService>();
        services.AddScoped<SectionAssistant>();
        services.AddScoped<SectionJudge>();       // client-criteria judge per section (eval loop, section scorecard)
        services.AddSingleton<SectionScorer>();   // stored AI score per section (workspace W5)
        services.AddSingleton<SectionImprover>(); // Improve with AI rounds (workspace W5)
        services.AddSingleton<KbReader>();        // reads uploaded company documents into knowledge-base suggestions
        return services;
    }
}

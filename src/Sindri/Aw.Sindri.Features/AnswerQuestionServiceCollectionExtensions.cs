using Aw.Kernel.Services;
using Aw.Sindri.Core.Answers;
using Aw.Sindri.Features.AnswerQuestion;
using Aw.Sindri.Features.Commands;
using Microsoft.Extensions.DependencyInjection;

namespace Aw.Sindri.Features;

/// <summary>Registers how an answer reaches a waiting run (#5251).</summary>
internal static class AnswerQuestionServiceCollectionExtensions
{
    /// <summary>Adds AnswerQuestion, the command behind 'sindri answer' (#2258, PR 9), and the delivery it shares with a Home decision.</summary>
    /// <param name="services">The service collection.</param>
    /// <returns>The same collection.</returns>
    internal static IServiceCollection AddAnswerQuestion(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        return services
            .AddScoped<QuestionAsks>().AddScoped<AnswerRoutes>().AddScoped<QuestionDelivery>().AddScoped<CallerAnswers>()
            .AddScoped<IValidator<AnswerQuestionRequest>, AcceptAllValidator<AnswerQuestionRequest>>()
            .AddCommand<AnswerQuestionRequest, AnswerQuestionResponse, AnswerQuestionService>();
    }
}

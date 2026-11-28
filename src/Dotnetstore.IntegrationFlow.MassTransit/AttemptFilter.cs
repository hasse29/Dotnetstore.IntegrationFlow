using MassTransit;

namespace Dotnetstore.IntegrationFlow.MassTransit;

/// <summary>Records every run of a consumer without changing its outcome.</summary>
internal sealed class AttemptFilter<TConsumer, TMessage>(Recorder recorder)
    : IFilter<ConsumerConsumeContext<TConsumer, TMessage>>
    where TConsumer : class
    where TMessage : class
{
    public async Task Send(
        ConsumerConsumeContext<TConsumer, TMessage> context,
        IPipe<ConsumerConsumeContext<TConsumer, TMessage>> next)
    {
        try
        {
            await next.Send(context).ConfigureAwait(false);
        }
        catch (Exception exception)
        {
            recorder.Attempted(context, TypeCache<TConsumer>.ShortName, exception);
            throw;
        }

        recorder.Attempted(context, TypeCache<TConsumer>.ShortName, failure: null);
    }

    public void Probe(ProbeContext context) => context.CreateFilterScope("integrationFlowAttempts");
}

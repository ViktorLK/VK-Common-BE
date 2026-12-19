using System;
using Azure.Messaging.ServiceBus;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using VK.Blocks.Core;
using VK.Blocks.Messaging;
using VK.Blocks.Messaging.AzureServiceBus.Consuming.Internal;
using VK.Blocks.Messaging.AzureServiceBus.Publishing.Internal;

namespace VK.Blocks.Messaging.AzureServiceBus;

public sealed partial class VKMessagingAzureServiceBusBlock
{
    static partial void RegisterBlockCustom(IVKMessagingAzureServiceBusBuilder builder)
    {
        var services = builder.Services;

        // Register ServiceBusClient fallback via TryAdd
        services.TryAddSingleton(sp =>
        {
            var options = sp.GetRequiredService<VKMessagingAzureServiceBusOptions>();
            if (string.IsNullOrWhiteSpace(options.ConnectionString))
            {
                throw new InvalidOperationException("Azure Service Bus requires a valid ConnectionString in VKMessagingAzureServiceBusOptions or a pre-registered ServiceBusClient.");
            }
            return new ServiceBusClient(options.ConnectionString);
        });

        // Register Publisher & Sender (AP.02 override exception: replacing InMemoryMessageBus with native ASB provider)
        services.AddSingleton<DefaultServiceBusMessagePublisher>();
        services.AddSingleton<IVKMessagePublisher>(sp => sp.GetRequiredService<DefaultServiceBusMessagePublisher>());
        services.AddSingleton<IVKCommandSender>(sp => sp.GetRequiredService<DefaultServiceBusMessagePublisher>());

        // Register Consumer (AP.02 override exception: native ASB consumer)
        services.AddSingleton<DefaultServiceBusMessageConsumer>();
        services.AddSingleton<IVKMessageConsumer>(sp => sp.GetRequiredService<DefaultServiceBusMessageConsumer>());
        services.AddSingleton<IHostedService>(sp => sp.GetRequiredService<DefaultServiceBusMessageConsumer>());
    }
}


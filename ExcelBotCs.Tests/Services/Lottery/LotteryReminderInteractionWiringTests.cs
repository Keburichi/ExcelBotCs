using System.Reflection;
using Discord;
using Discord.Interactions;
using Discord.WebSocket;
using ExcelBotCs.Discord;
using ExcelBotCs.Models.Config;
using ExcelBotCs.Modules.Lottery;
using ExcelBotCs.Services.Discord.Interfaces;
using ExcelBotCs.Services.Lottery.Interfaces;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Moq;

namespace ExcelBotCs.Tests.Services.Lottery;

/// <summary>
///     The Discord wiring for the reminder (spec §5.7, §10): the two commands and the opt-out component must be declared
///     exactly as the accepted copy and the posted button describe, or the interaction service never routes them.
/// </summary>
public class LotteryReminderInteractionWiringTests
{
    private static MethodInfo DeclaredMethod(string name)
    {
        return typeof(LotteryInteraction).GetMethod(name, BindingFlags.Public | BindingFlags.Instance)
               ?? throw new InvalidOperationException($"{nameof(LotteryInteraction)}.{name} is missing.");
    }

    [Fact]
    public void TheRemindersCommand_IsDeclaredAsLotteryReminders()
    {
        var attribute = DeclaredMethod(nameof(LotteryInteraction.Reminders))
            .GetCustomAttribute<SlashCommandAttribute>();

        attribute.ShouldNotBeNull();
        attribute!.Name.ShouldBe("reminders");
    }

    [Fact]
    public void TheOldRemindCommand_IsStillDeclared()
    {
        var attribute = DeclaredMethod(nameof(LotteryInteraction.Remind))
            .GetCustomAttribute<SlashCommandAttribute>();

        attribute.ShouldNotBeNull();
        attribute!.Name.ShouldBe("remind");
    }

    [Fact]
    public void TheOptOutButton_IsRoutedToTheHandler()
    {
        var handler = typeof(LotteryInteraction).GetMethods(BindingFlags.Public | BindingFlags.Instance)
            .SingleOrDefault(method => method.GetCustomAttribute<ComponentInteractionAttribute>() is not null
                                       && method.GetCustomAttribute<ComponentInteractionAttribute>()!.CustomId
                                       == LotteryReminderComponents.OptOutCustomId);

        handler.ShouldNotBeNull();
        handler!.Name.ShouldBe(nameof(LotteryInteraction.TurnOffReminders));
        handler.GetParameters().ShouldBeEmpty("the opt-out handler takes no component arguments");
    }

    /// <summary>
    ///     The attribute alone proves nothing: inside a command group Discord.Net prefixes the custom id with the group
    ///     name unless told otherwise, so this asks the real interaction service to route the id the button sends.
    /// </summary>
    [Fact]
    public async Task TheOptOutButton_IsFoundByTheInteractionService()
    {
        using var client = new DiscordSocketClient();
        using var interactions = new InteractionService(client);
        var services = new ServiceCollection()
            .AddSingleton(Mock.Of<ILotteryService>())
            .AddSingleton(Mock.Of<ILotteryReminderService>())
            .AddSingleton(Mock.Of<IDiscordBotClient>())
            .AddSingleton(Options.Create(new DiscordBotOptions()))
            .BuildServiceProvider();
        await interactions.AddModuleAsync<LotteryInteraction>(services);

        var click = new Mock<IComponentInteraction>();
        click.Setup(c => c.Data.CustomId).Returns(LotteryReminderComponents.OptOutCustomId);

        var result = interactions.SearchComponentCommand(click.Object);

        result.IsSuccess.ShouldBeTrue(result.ErrorReason);
        result.Command.MethodName.ShouldBe(nameof(LotteryInteraction.TurnOffReminders));
    }
}

namespace MedFlow.Application.Common.Interfaces;

/// <summary>Xabar ostidagi tugma (Telegram inline keyboard). CallbackData - 64 baytgacha.</summary>
public sealed record NotificationButton(string Text, string CallbackData);

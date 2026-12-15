namespace MedFlow.Application.Common.Interfaces;

/// <summary>Joriy so'rov foydalanuvchisi. HTTP so'rov bo'lmasa (fon servislari) UserId = null.</summary>
public interface ICurrentUser
{
    long? UserId { get; }
}

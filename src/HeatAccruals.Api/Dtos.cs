using HeatAccruals.Core;

namespace HeatAccruals.Api;

// ---- Запросы ----
public record LoginRequest(string Login, string Password);
public record ReadingRequest(int MeterId, int Year, int Month, decimal Value, string? PhotoPath);
public record CalculateRequest(int AccountId, int Year, int Month);
public record RecalculateRequest(int ReasonId, decimal? CorrectedCurrentReading); // автор берётся из токена
public record RepairRequestCreate(int AccountId, int? MeterId, string Description);

// ---- Строки из БД (имена полей сопоставляются с snake_case) ----
public class UserRow { public int Id { get; set; } public string PasswordHash { get; set; } = ""; public string Role { get; set; } = ""; }
public class AccountRow { public int Id { get; set; } public decimal AreaM2 { get; set; } public bool HasMeter { get; set; } public int CategoryId { get; set; } }
public class AccountInfo { public int Id { get; set; } public string Number { get; set; } = ""; public decimal AreaM2 { get; set; } public bool HasMeter { get; set; } public string BuildingCode { get; set; } = ""; }
public class MeterInfo { public int Id { get; set; } public string SerialCode { get; set; } = ""; public string Status { get; set; } = ""; public DateTime? NextVerificationDate { get; set; } }
public class MeterRow { public int Id { get; set; } public string Status { get; set; } = ""; }
public class AccrualRow { public int Id { get; set; } public int AccountId { get; set; } public DateTime Period { get; set; } public decimal Amount { get; set; } }
public class AccrualHistoryItem { public int Id { get; set; } public DateTime Period { get; set; } public string Method { get; set; } = ""; public decimal VolumeGcal { get; set; } public decimal Amount { get; set; } public decimal RecalcDelta { get; set; } }
public class ReceiptRow { public int Id { get; set; } public string Number { get; set; } = ""; public decimal VolumeGcal { get; set; } public decimal Amount { get; set; } public decimal RecalcDelta { get; set; } }

public class TariffRow
{
    public int Id { get; set; }
    public DateTime ValidFrom { get; set; }
    public DateTime? ValidTo { get; set; }
    public decimal PricePerGcal { get; set; }

    public Tariff ToTariff() => new(
        DateOnly.FromDateTime(ValidFrom),
        ValidTo is null ? null : DateOnly.FromDateTime(ValidTo.Value),
        PricePerGcal);
}

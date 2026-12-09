using System;
using System.Collections.Generic;

namespace RuralPharmacyPOS.Data
{
    public class DrugInfo
    {
        public long Id { get; set; }
        public string TradeNameEn { get; set; }
        public string TradeNameAr { get; set; }
        public string ActiveIngredients { get; set; }
        public string Concentration { get; set; }
        public string DosageForm { get; set; }
        public string Route { get; set; }
        public int TotalPackQty { get; set; } = 1;
        public int StripsPerBox { get; set; } = 1;
        public int UnitsPerStrip { get; set; } = 1;
        public string PackUnit { get; set; } = "tab";
        public string DrugClass { get; set; }
        public string UsesAr { get; set; }
        public string Manufacturer { get; set; }
        public double PriceEgp { get; set; }
        public double? OldPriceEgp { get; set; }
        public string Barcode { get; set; }
        public int MinStockUnits { get; set; }
        public int TotalStockUnits { get; set; }

        public string DisplayName => string.IsNullOrWhiteSpace(TradeNameAr) ? TradeNameEn : $"{TradeNameAr} ({TradeNameEn})";

        public double GetUnitPrice(string sellMode)
        {
            switch (sellMode)
            {
                case "STRIP":
                    return StripsPerBox > 0 ? Math.Round(PriceEgp / StripsPerBox, 2) : PriceEgp;
                case "UNIT":
                    return TotalPackQty > 0 ? Math.Round(PriceEgp / TotalPackQty, 2) : PriceEgp;
                default:
                    return Math.Round(PriceEgp, 2);
            }
        }

        public int GetBaseUnitsPerMode(string sellMode)
        {
            switch (sellMode)
            {
                case "STRIP":
                    return UnitsPerStrip > 0 ? UnitsPerStrip : 1;
                case "UNIT":
                    return 1;
                default:
                    return TotalPackQty > 0 ? TotalPackQty : 1;
            }
        }
    }

    public class BatchInfo
    {
        public long BatchId { get; set; }
        public long DrugId { get; set; }
        public string TradeNameEn { get; set; }
        public string TradeNameAr { get; set; }
        public long? SupplierId { get; set; }
        public string BatchNumber { get; set; }
        public string ExpiryDate { get; set; }
        public double CostPerBoxEgp { get; set; }
        public int QtyBaseUnits { get; set; }
        public int DaysUntilExpiry { get; set; }
    }

    public sealed class StockReceiptLine
    {
        public long DrugId { get; set; }
        public string DrugName { get; set; }
        public string Barcode { get; set; }
        public int TotalPackQty { get; set; }
        public int Boxes { get; set; }
        public int Bonus { get; set; }
        public double DiscountPercent { get; set; }
        public double CostPerBoxEgp { get; set; }
        public string ExpiryDateIso { get; set; }
        public string BatchNumber { get; set; }
        public int TotalBaseUnits => checked((Boxes + Bonus) * Math.Max(1, TotalPackQty));
        public double LineTotalEgp => Math.Round(Boxes * CostPerBoxEgp, 2);
    }

    public class PatientInfo
    {
        public long PatientId { get; set; }
        public string FullName { get; set; }
        public string Nickname { get; set; }
        public int? Age { get; set; }
        public string Gender { get; set; }
        public string Notes { get; set; }
        public double CreditBalanceEgp { get; set; }
        public string PhonesSummary { get; set; }
        public List<PatientPhone> Phones { get; set; } = new List<PatientPhone>();
    }

    public class PatientPhone
    {
        public long PhoneId { get; set; }
        public long PatientId { get; set; }
        public string PhoneNumber { get; set; }
        public string OwnerLabel { get; set; }
    }

    public class PrescriptionItemInput
    {
        public long DrugId { get; set; }
        public string TradeNameEn { get; set; }
        public string TradeNameAr { get; set; }
        public string DoseFrequency { get; set; }
        public string MealTiming { get; set; }
        public int DurationDays { get; set; }
        public int AvailableStockUnits { get; set; }
    }

    public class PrescriptionRecord
    {
        public long RxId { get; set; }
        public long PatientId { get; set; }
        public string DoctorName { get; set; }
        public string VisitDate { get; set; }
        public string DiagnosisNote { get; set; }
        public bool IsChronic { get; set; }
        public List<PrescriptionItemInput> Items { get; set; } = new List<PrescriptionItemInput>();
    }

    public class CartItem
    {
        public DrugInfo Drug { get; set; }
        public string SellMode { get; set; } = "BOX"; // BOX | STRIP | UNIT
        public int QtySold { get; set; } = 1;
        public double UnitPriceEgp { get; set; }
        public int BaseUnitsNeeded => Drug.GetBaseUnitsPerMode(SellMode) * QtySold;
        public double LineTotalEgp => Math.Round(UnitPriceEgp * QtySold, 2);
    }

    public class SaleSummary
    {
        public long SaleId { get; set; }
        public long? PatientId { get; set; }
        public string PatientName { get; set; }
        public string SaleType { get; set; }
        public double TotalEgp { get; set; }
        public double PaidCashEgp { get; set; }
        public double CreditAddedEgp { get; set; }
        public string CreatedAt { get; set; }
    }

    public class SaleItemDetail
    {
        public long SaleItemId { get; set; }
        public long SaleId { get; set; }
        public long DrugId { get; set; }
        public string DrugName { get; set; }
        public long? BatchId { get; set; }
        public string SellMode { get; set; }
        public int QtySold { get; set; }
        public int BaseUnitsDeducted { get; set; }
        public double UnitPriceEgp { get; set; }
        public double LineTotalEgp { get; set; }
    }

    public class ShiftSummary
    {
        public double TotalCashSalesEgp { get; set; }
        public double TotalCreditAddedEgp { get; set; }
        public double TotalCreditCollectionsEgp { get; set; }
        public double TotalReturnsEgp { get; set; }
        public double NetCashDrawerEgp => Math.Round(TotalCashSalesEgp + TotalCreditCollectionsEgp - TotalReturnsEgp, 2);
        public int SalesCount { get; set; }
    }

    public class CustomFieldDef
    {
        public long FieldId { get; set; }
        public string EntityType { get; set; } // PATIENT | DRUG | PRESCRIPTION
        public string FieldLabelAr { get; set; }
        public string FieldType { get; set; } // TEXT | NUMBER | YES_NO | DROPDOWN
        public string DropdownOptions { get; set; }
        public bool IsVisible { get; set; } = true;
        public int SortOrder { get; set; }
    }
}

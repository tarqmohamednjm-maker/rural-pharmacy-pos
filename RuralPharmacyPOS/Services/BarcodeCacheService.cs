using System;
using System.Collections.Generic;
using RuralPharmacyPOS.Data;

namespace RuralPharmacyPOS.Services
{
    public sealed class BarcodeCacheService
    {
        private readonly DrugRepository _drugRepo;
        private Dictionary<string, long> _barcodeToDrugId = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);

        public BarcodeCacheService(DrugRepository drugRepo)
        {
            _drugRepo = drugRepo;
        }

        public int Count => _barcodeToDrugId.Count;

        public void Reload()
        {
            var loaded = _drugRepo.LoadBarcodeMap();
            var normalized = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
            foreach (var entry in loaded)
                normalized[ArabicTextNormalizer.NormalizeDigits(entry.Key)] = entry.Value;
            _barcodeToDrugId = normalized;
        }

        public bool TryResolve(string barcode, out long drugId)
        {
            if (string.IsNullOrWhiteSpace(barcode))
            {
                drugId = 0;
                return false;
            }
            string normalized = ArabicTextNormalizer.NormalizeDigits(barcode.Trim());
            if (_barcodeToDrugId.TryGetValue(normalized, out drugId)) return true;
            return _barcodeToDrugId.TryGetValue(barcode.Trim(), out drugId);
        }
    }
}

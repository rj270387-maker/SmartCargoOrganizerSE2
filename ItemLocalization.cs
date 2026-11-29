using System;
using System.Collections.Generic;
namespace SmartCargoOrganizerSE2 {
    internal static class ItemLocalization {
        public static readonly Dictionary<string, string> Ru = new(StringComparer.OrdinalIgnoreCase) {
            { "SolarCell", "Солнечная ячейка" },
            { "PowerCell", "Энергоячейка" },
            { "CopperOre", "Медная руда" },
            { "SteelPlate", "Стальная пластина" },
            { "Display", "Дисплей" },
            { "SteelTube", "Стальная трубка" },
            { "IronOre", "Железная руда" },
            { "SiliconOre", "Кремниевая руда" },
            { "UraniumIngot", "Урановый слиток" },
            { "IronIngot", "Железный слиток" },
            { "UltraResistantPlate", "Сверхпрочная пластина" },
            { "SilverIngot", "Серебряный слиток" },
            { "GoldOre", "Золотая руда" },
            { "CobaltOre", "Кобальтовая руда" },
            { "Motor", "Мотор" },
            { "InteriorPlate", "Внутренняя пластина" },
            { "Heavy-dutyPlate", "Усиленная пластина" },
            { "PlatinumIngot", "Платиновый слиток" },
            { "Computer", "Компьютер" },
            { "BulletproofGlass", "Бронированное стекло" },
            { "GoldIngot", "Золотой слиток" },
            { "SiliconWafer", "Кремниевая пластина" },
            { "Compressor", "Компрессор" },
            { "IceOre", "Лёд" },
            { "PowerModule", "Силовой модуль" },
            { "LargeSteelTube", "Большая трубка" },
            { "Glass", "Стекло" },
            { "NickelIngot", "Никелевый слиток" },
            { "CobaltIngot", "Кобальтовый слиток" },
            { "StoneOre", "Камень" },
            { "CopperIngot", "Медный слиток" },
            { "MagnesiumPowder", "Порошок магния" },
            { "SilverOre", "Серебряная руда" },
            { "ConstructionComponent", "Строительный компонент" },
            { "PlatinumOre", "Платиновая руда" },
            { "TurbineBlades", "Лопатки турбины" },
            { "MetalGrid", "Металлическая решётка" },
            { "ScrapMetal", "Металлолом" },
            { "LeadOre", "Свинцовая руда" }, { "LeadBar", "Свинцовый слиток" }, { "HardDrive", "Жёсткий диск" }, { "Motherboard", "Материнская плата" }, { "PlatinumElectrode", "Платиновый электрод" }, { "PermanentMagnet", "Постоянный магнит" }, { "CombustionChamber", "Камера сгорания" }, { "PressurePipe", "Напорная труба" }, { "ChemicalSynthesizer", "Химический синтезатор" }, { "GatlingAmmoItem", "Патроны Гатлинга" },
            { "Superconductor", "Сверхпроводник" },
            { "NickelOre", "Никелевая руда" },
            { "ChromeCoating", "Хромовое покрытие" },
            { "Ice", "Лёд" },
            { "Stone", "Камень" },
            { "UraniumOre", "Урановая руда" },
            { "ElectronicParts", "Электронные детали" },
            { "MagnesiumOre", "Магниевая руда" },
            { "Girder", "Балка" },
        };
        public static string Translate(string raw, string locKey, bool isRu) => (Ru.TryGetValue(locKey, out var ru) || Ru.TryGetValue(raw, out ru)) ? (isRu ? $"{ru} ({raw})" : raw) : raw;
    }
}



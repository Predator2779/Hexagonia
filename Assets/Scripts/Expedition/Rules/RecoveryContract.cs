using System;

namespace Hexagonia.Expedition
{
    /// <summary>Хранит уровни навыков и оборудования и проводит приёмку тяжёлого образца.</summary>
    public sealed class RecoveryContract
    {
        public enum Gear
        {
            Magnet, Drill, Drive, Warehouse, Cutter, Air, Battery, Armor,
            Reach, Speed, Geology, Metallurgy, Crystals, Pack, Hold, Scanner, Fuel, Jetpack, Area, Tow
        }

        public const int MaxGearLevel = 10;
        private const int LegacyGearCount = 8;
        private readonly int[] _levels = new int[(int)Gear.Tow + 1];

        public int GearMask { get; private set; }
        public bool HasGear(Gear gear) => Level(gear) > 0;
        /// <summary>Возвращает текущий уровень навыка или оборудования от нуля до десяти.</summary>
        public int Level(Gear gear) => _levels[(int)gear];
        /// <summary>Возвращает отдельный снимок уровней для сохранения рейса.</summary>
        public int[] CaptureLevels() => (int[])_levels.Clone();
        /// <summary>Возвращает цену следующего уровня или ноль после максимального уровня.</summary>
        public int NextGearPrice(Gear gear)
        {
            int rank = Level(gear);
            if (gear == Gear.Tow && rank == 0) return UpgradePrice;
            int start = GearPrice(gear);
            return rank >= MaxGearLevel ? 0 : start + rank * (start / 3);
        }

        /// <summary>Возвращает суммарный бонус установленного оборудования.</summary>
        public float Bonus(Gear gear, float first, float step)
        {
            int level = Level(gear);
            return level == 0 ? 0 : first + (level - 1) * step;
        }

        /// <summary>Выбирает навык добычи по виду материала.</summary>
        public static Gear MineralSkill(string material) => material switch
        {
            "amethyst" or "crystal" => Gear.Crystals,
            "copper" or "iron" or "silver" or "gold" or "platinum" => Gear.Metallurgy,
            _ => Gear.Geology
        };

        /// <summary>
        /// Возвращает цену первого уровня. Полного трюма хватает на одно или два улучшения.
        /// Бур и первый трос нужны сюжету, поэтому они дешевле остальных.
        /// </summary>
        public static int GearPrice(Gear gear) => gear switch
        {
            Gear.Magnet => 200, Gear.Drill => 115, Gear.Drive => 450, Gear.Warehouse => 380,
            Gear.Cutter => 575, Gear.Air => 280, Gear.Battery => 250, Gear.Armor => 400,
            Gear.Reach => 180, Gear.Speed => 220, Gear.Geology => 110, Gear.Metallurgy => 150,
            Gear.Crystals => 180, Gear.Pack => 190, Gear.Hold => 260, Gear.Scanner => 220,
            Gear.Fuel => 280, Gear.Jetpack => 260, Gear.Area => 310, Gear.Tow => 260, _ => 0
        };

        /// <summary>Оплачивает следующий уровень и сразу применяет прирост вместимости грузового модуля.</summary>
        public bool TryBuyGear(Sortie cargo, Gear gear)
        {
            if (gear == Gear.Tow && !Reinforced) return TryBuyReinforcement(cargo);
            if (gear is Gear.Drill or Gear.Cutter || !cargo.TrySpend(NextGearPrice(gear))) return false;
            _levels[(int)gear]++;
            GearMask |= 1 << (int)gear;
            if (gear == Gear.Warehouse) cargo.ExpandWarehouse();
            if (gear == Gear.Pack) cargo.ExpandPack();
            if (gear == Gear.Hold) cargo.ExpandHold();
            return true;
        }

        /// <summary>Покупает первый бур за кредиты и открывает его в полёте.</summary>
        public bool TryBuyDrill(Sortie cargo)
        {
            if (HasGear(Gear.Drill)) return true;
            if (!cargo.TrySpend(GearPrice(Gear.Drill))) return false;
            _levels[(int)Gear.Drill] = 1;
            GearMask |= 1 << (int)Gear.Drill;
            return true;
        }

        /// <summary>Восстанавливает уровни и состояние контракта, включая сохранения со старым набором покупок.</summary>
        public void Restore(bool reinforced, bool completed, int gearMask, int[] levels = null)
        {
            Reinforced = reinforced;
            Completed = completed;
            GearMask = gearMask;
            for (int i = 0; i < _levels.Length; i++)
                _levels[i] = levels != null && i < levels.Length ? Math.Clamp(levels[i], 0, MaxGearLevel) :
                    i < LegacyGearCount && (gearMask & (1 << i)) != 0 ? 1 : 0;
            if (reinforced) _levels[(int)Gear.Tow] = Math.Max(1, _levels[(int)Gear.Tow]);
        }

        public int UpgradePrice { get; }
        public int Reward { get; }
        public bool Reinforced { get; private set; }
        public bool Completed { get; private set; }
        public bool CanDeliver => Reinforced && !Completed;

        /// <summary>Задаёт цену усиления и выплату станции за доставку.</summary>
        public RecoveryContract(int upgradePrice, int reward)
        {
            if (upgradePrice <= 0) throw new ArgumentOutOfRangeException(nameof(upgradePrice));
            if (reward <= 0) throw new ArgumentOutOfRangeException(nameof(reward));
            UpgradePrice = upgradePrice;
            Reward = reward;
        }

        /// <summary>Устанавливает усиленный трос после однократной оплаты.</summary>
        public bool TryBuyReinforcement(Sortie cargo)
        {
            if (Reinforced || !cargo.TrySpend(UpgradePrice)) return false;
            Reinforced = true;
            _levels[(int)Gear.Tow] = 1;
            return true;
        }

        /// <summary>Завершает приёмку после подтверждённой передачи целевого образца.</summary>
        public bool TryComplete(Sortie cargo)
        {
            if (!CanDeliver) return false;
            Completed = true;
            cargo.AddCredits(Reward);
            return true;
        }
    }
}

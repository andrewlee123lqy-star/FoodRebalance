using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;

namespace FoodRebalance
{
    public class FoodSettings : ModSettings
    {
        public int tier = 2; // 0 light, 1 standard, 2 hardcore
        public float hungerRateMultiplier = 1.25f;

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref tier, "tier", 2);
            Scribe_Values.Look(ref hungerRateMultiplier, "hungerRateMultiplier", 1.25f);
        }
    }

    public class FoodRebalanceMod : Mod
    {
        public static FoodSettings Settings;

        public FoodRebalanceMod(ModContentPack content) : base(content)
        {
            Settings = GetSettings<FoodSettings>();
        }

        public override string SettingsCategory()
        {
            return "硬核食物与农业";
        }

        public override void DoSettingsWindowContents(Rect inRect)
        {
            Listing_Standard list = new Listing_Standard();
            list.Begin(inRect);
            list.Label("选择强度：");
            if (list.RadioButton("轻量：默认饥饿下 50 格沃土水稻约养活 3.8 人", Settings.tier == 0))
            {
                Settings.tier = 0;
                FoodRebalanceApply.Apply();
            }
            if (list.RadioButton("标准：默认饥饿下 50 格沃土水稻约养活 2.6 人", Settings.tier == 1))
            {
                Settings.tier = 1;
                FoodRebalanceApply.Apply();
            }
            if (list.RadioButton("硬核：默认饥饿下 50 格沃土水稻约养活 1.5 人", Settings.tier == 2))
            {
                Settings.tier = 2;
                FoodRebalanceApply.Apply();
            }
            list.Gap(8f);
            list.Label("人形饥饿速率倍率：" + Settings.hungerRateMultiplier.ToString("0.00") + "x（1.25x 约等于每天两餐）");
            Settings.hungerRateMultiplier = list.Slider(Settings.hungerRateMultiplier, 1f, 2.5f);
            if (list.ButtonText("应用饥饿速率"))
            {
                FoodRebalanceApply.Apply();
            }
            list.Gap(8f);
            list.Label("修改作物生长/产量、沃土与水培肥力、餐食原料和工作量、营养膏与干草。");
            list.Label("老存档可直接加载；正在生长的作物会按新生长天数重新计算成熟时间。");
            list.End();
        }

        public override void WriteSettings()
        {
            base.WriteSettings();
            FoodRebalanceApply.Apply();
        }
    }

    [StaticConstructorOnStartup]
    public static class FoodRebalanceBootstrap
    {
        static FoodRebalanceBootstrap()
        {
            FoodRebalanceApply.Apply();
        }
    }

    public static class FoodRebalanceApply
    {
        private static bool basesCaptured;
        private static readonly Dictionary<PlantProperties, float> sowWorkBase = new Dictionary<PlantProperties, float>();
        private static readonly Dictionary<PlantProperties, float> harvestWorkBase = new Dictionary<PlantProperties, float>();
        private static readonly Dictionary<RecipeDef, float> recipeWorkBase = new Dictionary<RecipeDef, float>();
        private static readonly Dictionary<ThingDef, float> mealWorkBase = new Dictionary<ThingDef, float>();
        private static readonly Dictionary<RaceProperties, float> hungerRateBase = new Dictionary<RaceProperties, float>();

        private class TierData
        {
            public float rich;
            public float hydro;
            public float riceGrow;
            public int riceYield;
            public float potatoGrow;
            public int potatoYield;
            public float cornGrow;
            public int cornYield;
            public float hayGrow;
            public int hayYield;
            public float simpleRaw;
            public float fineRaw;
            public float lavishRaw;
            public float workMult;
            public float pasteNutrition;
        }

        private static TierData GetTier()
        {
            int tier = FoodRebalanceMod.Settings == null ? 2 : FoodRebalanceMod.Settings.tier;
            if (tier == 0)
            {
                return new TierData
                {
                    rich = 1.35f, hydro = 2.4f,
                    riceGrow = 3.4f, riceYield = 6,
                    potatoGrow = 6.0f, potatoYield = 11,
                    cornGrow = 11.4f, cornYield = 22,
                    hayGrow = 7.2f, hayYield = 16,
                    simpleRaw = 0.7f, fineRaw = 0.8f, lavishRaw = 1.0f,
                    workMult = 1.15f, pasteNutrition = 0.55f
                };
            }
            if (tier == 1)
            {
                return new TierData
                {
                    rich = 1.3f, hydro = 2.2f,
                    riceGrow = 3.8f, riceYield = 6,
                    potatoGrow = 6.2f, potatoYield = 11,
                    cornGrow = 11.5f, cornYield = 22,
                    hayGrow = 7.5f, hayYield = 15,
                    simpleRaw = 0.9f, fineRaw = 0.9f, lavishRaw = 1.1f,
                    workMult = 1.25f, pasteNutrition = 0.45f
                };
            }
            return new TierData
            {
                rich = 1.2f, hydro = 2.0f,
                riceGrow = 4.5f, riceYield = 5,
                potatoGrow = 6.8f, potatoYield = 10,
                cornGrow = 12.5f, cornYield = 20,
                hayGrow = 8f, hayYield = 13,
                simpleRaw = 1.0f, fineRaw = 1.0f, lavishRaw = 1.2f,
                workMult = 1.4f, pasteNutrition = 0.35f
            };
        }

        public static void Apply()
        {
            TierData d = GetTier();
            CaptureBases();

            SetFertility("SoilRich", d.rich);
            SetFertility("HydroponicsBasin", d.hydro);

            ApplyPlant("Plant_Rice", d.riceGrow, d.riceYield, d.workMult, true);
            ApplyPlant("Plant_Potato", d.potatoGrow, d.potatoYield, d.workMult, true);
            ApplyPlant("Plant_Corn", d.cornGrow, d.cornYield, d.workMult, true);
            ApplyPlant("Plant_Haygrass", d.hayGrow, d.hayYield, d.workMult, false);

            ApplyMealRecipes(d);
            ApplyMealWork(d.workMult);
            SetStat("MealNutrientPaste", StatDefOf.Nutrition, d.pasteNutrition);
            ApplyHungerRate();
        }

        private static void CaptureBases()
        {
            if (basesCaptured) return;
            basesCaptured = true;
            foreach (ThingDef def in DefDatabase<ThingDef>.AllDefs)
            {
                if (def.plant != null)
                {
                    sowWorkBase[def.plant] = def.plant.sowWork;
                    harvestWorkBase[def.plant] = def.plant.harvestWork;
                }
                if (def.race != null && def.race.Humanlike && !hungerRateBase.ContainsKey(def.race))
                {
                    hungerRateBase[def.race] = def.race.baseHungerRate;
                }
                if (def.defName == "MealSimple" || def.defName.StartsWith("MealFine") || def.defName.StartsWith("MealLavish"))
                {
                    mealWorkBase[def] = def.GetStatValueAbstract(StatDefOf.WorkToMake);
                }
            }
            foreach (RecipeDef recipe in DefDatabase<RecipeDef>.AllDefs)
            {
                if (IsMealRecipe(recipe)) recipeWorkBase[recipe] = recipe.workAmount;
            }
        }

        private static void SetFertility(string defName, float value)
        {
            TerrainDef terrain = DefDatabase<TerrainDef>.GetNamedSilentFail(defName);
            if (terrain != null)
            {
                terrain.fertility = value;
                return;
            }
            ThingDef thing = DefDatabase<ThingDef>.GetNamedSilentFail(defName);
            if (thing != null) thing.fertility = value;
        }

        private static void ApplyPlant(string defName, float growDays, int yield, float workMult, bool isCrop)
        {
            ThingDef def = DefDatabase<ThingDef>.GetNamedSilentFail(defName);
            if (def == null || def.plant == null) return;
            def.plant.growDays = growDays;
            def.plant.harvestYield = yield;
            float sow;
            if (sowWorkBase.TryGetValue(def.plant, out sow) && sow > 0f) def.plant.sowWork = sow * workMult;
            float harvest;
            if (harvestWorkBase.TryGetValue(def.plant, out harvest) && harvest > 0f) def.plant.harvestWork = harvest * workMult;
        }

        private static bool IsMealRecipe(RecipeDef recipe)
        {
            if (recipe == null || recipe.products == null) return false;
            for (int i = 0; i < recipe.products.Count; i++)
            {
                ThingDefCountClass p = recipe.products[i];
                if (p == null || p.thingDef == null) continue;
                string n = p.thingDef.defName;
                if (n == "MealSimple" || n.StartsWith("MealFine") || n.StartsWith("MealLavish")) return true;
            }
            return false;
        }

        private static void ApplyHungerRate()
        {
            float multiplier = FoodRebalanceMod.Settings == null ? 1.25f : Mathf.Clamp(FoodRebalanceMod.Settings.hungerRateMultiplier, 1f, 2.5f);
            foreach (KeyValuePair<RaceProperties, float> kvp in hungerRateBase)
            {
                if (kvp.Key != null) kvp.Key.baseHungerRate = kvp.Value * multiplier;
            }
        }

        private static void ApplyMealRecipes(TierData d)
        {
            foreach (RecipeDef recipe in DefDatabase<RecipeDef>.AllDefs)
            {
                if (recipe.products == null || recipe.ingredients == null || recipe.ingredients.Count == 0) continue;
                float perMeal = -1f;
                int productCount = 1;
                for (int i = 0; i < recipe.products.Count; i++)
                {
                    ThingDefCountClass product = recipe.products[i];
                    if (product == null || product.thingDef == null) continue;
                    string name = product.thingDef.defName;
                    if (name == "MealSimple") { perMeal = d.simpleRaw; productCount = product.count; }
                    else if (name.StartsWith("MealFine")) { perMeal = d.fineRaw; productCount = product.count; }
                    else if (name.StartsWith("MealLavish")) { perMeal = d.lavishRaw; productCount = product.count; }
                    if (perMeal > 0f) break;
                }
                if (perMeal <= 0f) continue;
                float total = perMeal * productCount;
                int count = recipe.ingredients.Count;
                for (int i = 0; i < count; i++) recipe.ingredients[i].SetBaseCount(total / count);
            }
        }

        private static void ApplyMealWork(float workMult)
        {
            foreach (KeyValuePair<ThingDef, float> kvp in mealWorkBase)
            {
                if (kvp.Key == null) continue;
                SetStat(kvp.Key, StatDefOf.WorkToMake, kvp.Value * workMult);
            }
            foreach (KeyValuePair<RecipeDef, float> kvp in recipeWorkBase)
            {
                if (kvp.Key != null && kvp.Value > 0f) kvp.Key.workAmount = kvp.Value * workMult;
            }
        }

        private static void SetStat(string defName, StatDef stat, float value)
        {
            ThingDef def = DefDatabase<ThingDef>.GetNamedSilentFail(defName);
            if (def != null) SetStat(def, stat, value);
        }

        private static void SetStat(ThingDef def, StatDef stat, float value)
        {
            if (def.statBases == null) def.statBases = new List<StatModifier>();
            for (int i = 0; i < def.statBases.Count; i++)
            {
                if (def.statBases[i] != null && def.statBases[i].stat == stat)
                {
                    def.statBases[i].value = value;
                    return;
                }
            }
            def.statBases.Add(new StatModifier { stat = stat, value = value });
        }
    }
}

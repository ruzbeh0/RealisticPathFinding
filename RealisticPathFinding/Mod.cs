using Colossal.IO.AssetDatabase;
using Colossal.Logging;
using Colossal.PSI.Environment;
using Game;
using Game.Modding;
using Game.SceneFlow;
using HarmonyLib;
using RealisticPathFinding.Systems;
using RealisticPathFinding.Utils;
using System.IO;
using System.Linq;
using Unity.Collections;
using Unity.Entities;

namespace RealisticPathFinding
{
    public class Mod : IMod
    {
        public static readonly string harmonyID = "RealisticPathFinding";
        public static ILog log = LogManager.GetLogger($"{nameof(RealisticPathFinding)}.{nameof(Mod)}").SetShowsErrorsInUI(false);
        public static Setting m_Setting;
        // Mods Settings Folder
        public static string SettingsFolder = Path.Combine(EnvPath.kUserDataPath, "ModsSettings", nameof(RealisticPathFinding));

        public void OnLoad(UpdateSystem updateSystem)
        {
#if !DEBUG
            log.effectivenessLevel = Level.Warn;
#endif
            log.Info(nameof(OnLoad));
            GameApiCompatibility.Validate();

            if (!Directory.Exists(SettingsFolder))
            {
                Directory.CreateDirectory(SettingsFolder);
            }

            if (GameManager.instance.modManager.TryGetExecutableAsset(this, out var asset))
                log.Info($"Current mod asset at {asset.path}");

            m_Setting = new Setting(this);
            AssetDatabase.global.LoadSettings(nameof(RealisticPathFinding), m_Setting, new Setting(this));
            m_Setting.RegisterInOptionsUI();
            GameManager.instance.localizationManager.AddSource("en-US", new LocaleEN(m_Setting));

            EnsureSettingsFileExists();

            bool realisticTripsMod = false;
            foreach (var modInfo in GameManager.instance.modManager)
            {
                if (modInfo.asset.name.Equals("Time2Work"))
                {
                    Mod.log.Info("Realistic Trips detected; its clock factor will be read when simulation runs.");
                    realisticTripsMod = true;
                }
            }
            Time2WorkInterop.Configure(realisticTripsMod);

            // Patch first: a missing overload must not leave vanilla disabled.
            var harmony = new Harmony(harmonyID);
            try
            {
                harmony.PatchAll(typeof(Mod).Assembly);
            }
            catch
            {
                harmony.UnpatchAll(harmonyID);
                throw;
            }
            foreach (var patchedMethod in harmony.GetPatchedMethods())
                log.Info($"Patched: {patchedMethod.DeclaringType?.FullName}.{patchedMethod.Name}");

            // Disable original systems
            World.DefaultGameObjectInjectionWorld.GetOrCreateSystemManaged<Game.Simulation.ResidentAISystem>().Enabled = false;
            World.DefaultGameObjectInjectionWorld.GetOrCreateSystemManaged<Game.Simulation.ResidentAISystem.Actions>().Enabled = false;
            World.DefaultGameObjectInjectionWorld.GetOrCreateSystemManaged<Game.Simulation.TripNeededSystem>().Enabled = false;
            //if (!realisticTripsMod)
            World.DefaultGameObjectInjectionWorld.GetOrCreateSystemManaged<Game.Simulation.ResourceBuyerSystem>().Enabled = false;


            //updateSystem.UpdateAfter<RealisticPathFinding.Systems.ScaleWaitingTimesSystem, Game.Simulation.WaitingPassengersSystem>(SystemUpdatePhase.GameSimulation);
            updateSystem.UpdateAt<RealisticPathFinding.Systems.RPFResidentAISystem>(SystemUpdatePhase.GameSimulation);
            updateSystem.UpdateAfter<RealisticPathFinding.Systems.RPFResidentActionsSystem, RealisticPathFinding.Systems.RPFResidentAISystem>(SystemUpdatePhase.GameSimulation);
            //updateSystem.UpdateAfter<Game.Simulation.ResidentAISystem.Actions,RealisticPathFinding.Systems.RPFResidentAISystem>(SystemUpdatePhase.GameSimulation);
            //updateSystem.UpdateAfter<RealisticPathFinding.Systems.RPFResidentAISystem, Game.Simulation.ResidentAISystem>(SystemUpdatePhase.GameSimulation);
            updateSystem.UpdateAt<RealisticPathFinding.Systems.WalkSpeedUpdaterSystem>(SystemUpdatePhase.GameSimulation);
            updateSystem.UpdateBefore<RealisticPathFinding.Systems.CarTurnAndHierarchyBiasSystem, Game.Pathfind.LanesModifiedSystem>(SystemUpdatePhase.ModificationEnd);
            updateSystem.UpdateBefore<RealisticPathFinding.Systems.CarPrefabTurnCostFactorSystem, Game.Pathfind.LanesModifiedSystem>(SystemUpdatePhase.ModificationEnd);
            updateSystem.UpdateAt<RealisticPathFinding.Systems.PedestrianWalkCostFactorSystem>(SystemUpdatePhase.GameSimulation);
            updateSystem.UpdateAt<RealisticPathFinding.Systems.PedestrianCrosswalkCostFactorSystem>(SystemUpdatePhase.GameSimulation);
            updateSystem.UpdateAt<RealisticPathFinding.Systems.TaxiStandCrowdingSystem>(SystemUpdatePhase.GameSimulation);
            updateSystem.UpdateAt<RealisticPathFinding.Systems.CarCongestionEwmaSystem>(SystemUpdatePhase.GameSimulation);
            updateSystem.UpdateAt<RealisticPathFinding.Systems.BicycleOwnerLimiterSystem>(SystemUpdatePhase.GameSimulation);
            // Anchor the replacements to the systems they replace: with the same interval they inherit the vanilla
            // update offset. UpdateAt takes a new automatic slot, which also moves other vanilla interval-16 systems.
            updateSystem.UpdateAfter<RealisticPathFinding.Systems.RPFTripNeededSystem, Game.Simulation.TripNeededSystem>(SystemUpdatePhase.GameSimulation);
            //if(!realisticTripsMod) 
            updateSystem.UpdateAfter<RealisticPathFinding.Systems.RPFResourceBuyerSystem, Game.Simulation.ResourceBuyerSystem>(SystemUpdatePhase.GameSimulation);


        }

        public void OnDispose()
        {
            log.Info(nameof(OnDispose));
            new Harmony(harmonyID).UnpatchAll(harmonyID);
            Time2WorkInterop.Configure(false);
            if (m_Setting != null)
            {
                m_Setting.UnregisterInOptionsUI();
                m_Setting = null;
            }
        }

        private static void EnsureSettingsFileExists()
        {
            string settingsFile = Path.Combine(SettingsFolder, $"{nameof(RealisticPathFinding)}.coc");
            if (File.Exists(settingsFile))
                return;

            m_Setting.ApplyAndSave();
            log.Info($"Created default settings file at {settingsFile}");
        }
    }
}

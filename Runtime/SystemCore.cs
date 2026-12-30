using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using DatastoresDX.Runtime;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using UnityEngine.Assemblies;

namespace SystemCoreSystem
{
    public partial class SystemCore : MonoBehaviour
    {
        private static List<Type> m_keySystemTypes = new();
        private static List<Type> m_gameSystemTypes = new();

        private static Dictionary<Type, AKeySystem> m_keySystems = new();
        private static Dictionary<Type, AGameSystem> m_gameSystems = new();

        public static SystemCore Instance { get; private set; }
        private GameObject m_keySystemContainer;
        private GameObject m_gameSystemContainer;

        // Async inits can still set these after OnDestroy, so reset them between play sessions.
        [AutoStaticsCleanup]
        private static bool m_keySystemsInitialized = false;
        [AutoStaticsCleanup]
        private static Action m_toCallWhenKeySystemsInitialized;

        [AutoStaticsCleanup]
        private static bool m_gameSystemsInitialized = false;
        [AutoStaticsCleanup]
        private static Action m_toCallWhenGameSystemInitialized;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void OnBeforeSceneLoadRuntimeMethod()
        {
            GameObject systemCoreGO = new GameObject("SystemCore");
            systemCoreGO.AddComponent<SystemCore>();
            DontDestroyOnLoad(systemCoreGO);
        }

        public async void Awake()
        {
            if (Instance)
            {
                Destroy(gameObject);
                return;
            }
            
            Instance = this;
            CollectSubsystemTypes();
            CreateSubsystemContainers();

            try
            {
                await Datastores.InitializePipelines();
                if (this == null) // If play mode is stopped during the await, early out.
                {
                    return;
                }
                await CreateKeySystems();
            }
            catch (Exception ex)
            {
                Debug.LogException(ex);
            }
        }

        private void OnApplicationQuit()
        {
            if (Instance != this)
            {
                return;
            }

            m_gameSystemsInitialized = false;
            m_keySystemsInitialized = false;
            foreach (AGameSystem subsystem in m_gameSystems.Values)
            {
                _ = subsystem.Deinitialize();
            }
            foreach (AKeySystem subsystem in m_keySystems.Values)
            {
                _ = subsystem.Deinitialize();
            }
        }

        public void OnDestroy()
        {
            if (Instance != this)
            {
                return;
            }

            Instance = null;
            m_keySystemsInitialized = false;
            m_gameSystemsInitialized = false;
            m_toCallWhenKeySystemsInitialized = null;
            m_toCallWhenGameSystemInitialized = null;
            m_keySystems.Clear();
            m_gameSystems.Clear();
        }

        private void CreateSubsystemContainers()
        {
            m_keySystemContainer = new GameObject("KeySystems");
            m_keySystemContainer.transform.SetParent(transform);

            m_gameSystemContainer = new GameObject("GameSystems");
            m_gameSystemContainer.transform.SetParent(transform);
        }

        private void CollectSubsystemTypes()
        {
            m_keySystemTypes.Clear();
            m_gameSystemTypes.Clear();

            string coreName = typeof(ASubsystem).Assembly.GetName().Name;
            IEnumerable<Type> subsystemTypes = CurrentAssemblies.GetLoadedAssemblies()
                .Where(a => a.GetName().Name == coreName || a.GetReferencedAssemblies().Any(r => r.Name == coreName))
                .SelectMany(assembly => assembly.GetTypes())
                .Where(x => typeof(ASubsystem).IsAssignableFrom(x) && !x.IsAbstract && x.IsClass);
            foreach (Type subsystemType in subsystemTypes)
            {
                if (typeof(AKeySystem).IsAssignableFrom(subsystemType))
                {
                    m_keySystemTypes.Add(subsystemType);
                }
                else if (typeof(AGameSystem).IsAssignableFrom(subsystemType))
                {
                    m_gameSystemTypes.Add(subsystemType);
                }
            }
        }

        private async Task CreateKeySystems()
        {
            m_keySystemsInitialized = false;

            if (m_keySystems.Count > 0)
            {
                await DestroyKeySystems();
            }
            
            List<Task> initTasks = new();
            foreach (Type keySystemType in m_keySystemTypes)
            {
                GameObject keySystemGO = new GameObject(keySystemType.Name);
                keySystemGO.transform.SetParent(m_keySystemContainer.transform);
                AKeySystem keySystem = (AKeySystem)keySystemGO.AddComponent(keySystemType);
                initTasks.Add(keySystem.Initialize());
                m_keySystems.Add(keySystemType, keySystem);
            }

            await Task.WhenAll(initTasks);
            if (this == null)
            {
                return; // Play stopped while a key system was still initializing.
            }

            // Call everyone's OnAfterInitialized()
            foreach (AKeySystem subsystem in m_keySystems.Values)
            {
                subsystem.OnAfterInitialized();
            }

            m_keySystemsInitialized = true;
            m_toCallWhenKeySystemsInitialized?.Invoke();
            m_toCallWhenKeySystemsInitialized = null;
        }

        /// <summary>
        /// Call this from game.
        /// </summary>
        public async Task CreateGameSystems()
        {
            m_gameSystemsInitialized = false;

            if (m_gameSystems.Count > 0)
            {
                await DestroyGameSystems();
            }
            
            List<Task> initTasks = new();
            foreach (Type gameSystemType in m_gameSystemTypes)
            {
                GameObject gameSystemGO = new GameObject(gameSystemType.Name);
                gameSystemGO.transform.SetParent(m_gameSystemContainer.transform);
                AGameSystem gameSystem = (AGameSystem)gameSystemGO.AddComponent(gameSystemType);
                initTasks.Add(gameSystem.Initialize());
                m_gameSystems.Add(gameSystemType, gameSystem);
            }

            await Task.WhenAll(initTasks);

            // Call everyone's OnAfterInitialized()
            foreach (AGameSystem subsystem in m_gameSystems.Values)
            {
                subsystem.OnAfterInitialized();
            }

            m_gameSystemsInitialized = true;
            m_toCallWhenGameSystemInitialized?.Invoke();
            m_toCallWhenGameSystemInitialized = null;
        }

        private async Task DestroyKeySystems()
        {
            m_keySystemsInitialized = false;

            List<Task> deinitTasks = new();
            foreach (AKeySystem subsystem in m_keySystems.Values)
            {
                deinitTasks.Add(subsystem.Deinitialize());
            }

            await Task.WhenAll(deinitTasks);

            foreach (AKeySystem subsystem in m_keySystems.Values)
            {
                Destroy(subsystem.gameObject);
            }

            m_keySystems.Clear();
        }

        public async Task DestroyGameSystems()
        {
            m_gameSystemsInitialized = false;

            List<Task> deinitTasks = new();
            foreach (AGameSystem subsystem in m_gameSystems.Values)
            {
                deinitTasks.Add(DeinitializeAndLog(subsystem));
            }

            await Task.WhenAll(deinitTasks);

            foreach (AGameSystem subsystem in m_gameSystems.Values)
            {
                if (subsystem == null)
                {
                    continue;
                }
                
                if (subsystem.gameObject != null)
                {
                    Destroy(subsystem.gameObject);   
                }
            }

            m_gameSystems.Clear();
        }

        // Logged, not thrown, so the rest still get destroyed and a new session can start.
        private static async Task DeinitializeAndLog(ASubsystem subsystem)
        {
            try
            {
                await subsystem.Deinitialize();
            }
            catch (Exception ex)
            {
                Debug.LogException(ex, subsystem);
            }
        }

        public static T GetKeySystem<T>() where T : AKeySystem
        {
            m_keySystems.TryGetValue(typeof(T), out AKeySystem system);
            return (T)system;
        }

        public static T GetGameSystem<T>() where T : AGameSystem
        {
            m_gameSystems.TryGetValue(typeof(T), out AGameSystem system);
            return (T)system;
        }

        public static async Task ResetKeySystems()
        {
            if (Instance == null)
            {
                return;
            }

            m_keySystemsInitialized = false;

            List<Task> deinitTasks = new();
            foreach (AKeySystem subsystem in m_keySystems.Values)
            {
                deinitTasks.Add(subsystem.Deinitialize());
            }

            await Task.WhenAll(deinitTasks);

            List<Task> initTasks = new();
            foreach (AKeySystem subsystem in m_keySystems.Values)
            {
                initTasks.Add(subsystem.Initialize());
            }

            await Task.WhenAll(initTasks);
            
            foreach (AKeySystem keySystem in m_keySystems.Values)
            {
                keySystem.OnAfterInitialized();
            }

            m_keySystemsInitialized = true;
            m_toCallWhenKeySystemsInitialized?.Invoke();
            m_toCallWhenKeySystemsInitialized = null;
        }

        public static void OnKeySystemsInitializedOrImmediate(Action toCall)
        {
            if (m_keySystemsInitialized)
            {
                toCall?.Invoke();
            }
            else
            {
                m_toCallWhenKeySystemsInitialized += toCall;
            }
        }

        public static void OnGameSystemsInitializedOrImmediate(Action toCall)
        {
            if (m_gameSystemsInitialized)
            {
                toCall?.Invoke();
            }
            else
            {
                m_toCallWhenGameSystemInitialized += toCall;
            }
        }
    }
}

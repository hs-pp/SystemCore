using System;
using System.Threading.Tasks;
using UnityEngine;

namespace SystemCoreSystem
{
    public abstract class ASubsystem : MonoBehaviour
    {
        public bool IsInitialized { get; private set; }
        private static Action m_onSystemInitialized;

        /// <summary>
        /// This is where we should load assets and initially setup the subsystem.
        /// </summary>
        /// <returns></returns>
        public virtual Task OnInitialize()
        {
            return Task.CompletedTask;
        }

        /// <summary>
        /// Called after all subsystems finish initializing.
        /// This is typically for things like subsystems interacting with other subsystems and running logic after all
        /// loadable things have finished loading.
        /// </summary>
        public virtual void OnAfterInitialized() { }

        /// <summary>
        /// Deinitializing should effectively reset everything to default in the Subsystem.
        /// </summary>
        public virtual Task OnDeinitialize()
        {
            return Task.CompletedTask;
        }

        public async Task Initialize()
        {
            await OnInitialize();
            IsInitialized = true;
            m_onSystemInitialized?.Invoke();
            m_onSystemInitialized = null;
        }

        public async Task Deinitialize()
        {
            await OnDeinitialize();
            IsInitialized = false;
        }

        public void OnInitializedOrCallImmediately(Action onInit)
        {
            if (IsInitialized)
            {
                onInit?.Invoke();
            }
            else
            {
                m_onSystemInitialized += onInit;
            }
        }
    }
}
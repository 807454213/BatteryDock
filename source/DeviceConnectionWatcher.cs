using System;
using System.Collections.Generic;
using Windows.Devices.Enumeration;

namespace BatteryDock
{
    // Watch paired Classic Bluetooth and LE devices without starting a connection.
    internal sealed class DeviceConnectionWatcher : IDisposable
    {
        private const string ConnectedProperty = "System.Devices.Aep.IsConnected";
        private readonly object gate = new object();
        private readonly Dictionary<string, bool> connections = new Dictionary<string, bool>();
        private DeviceWatcher watcher;
        private bool disposed;
        internal event Action Changed;

        internal bool IsRunning
        {
            get
            {
                if (disposed || watcher == null) return false;
                DeviceWatcherStatus status = watcher.Status;
                return status == DeviceWatcherStatus.Started || status == DeviceWatcherStatus.EnumerationCompleted;
            }
        }

        internal void Start()
        {
            string query = "(System.Devices.Aep.ProtocolId:=\"{e0cbf06c-cd8b-4647-bb8a-263b43f0f974}\" OR " +
                "System.Devices.Aep.ProtocolId:=\"{bb7bb05e-5972-42b5-94fc-76eaa7084d49}\") AND " +
                "System.Devices.Aep.IsPaired:=System.StructuredQueryType.Boolean#True";
            watcher = DeviceInformation.CreateWatcher(query, new string[] { ConnectedProperty }, DeviceInformationKind.AssociationEndpoint);
            watcher.Added += OnAdded;
            watcher.Updated += OnUpdated;
            watcher.Removed += OnRemoved;
            watcher.Start();
        }

        private void OnAdded(DeviceWatcher sender, DeviceInformation device)
        {
            TrackConnection(device.Id, device.Properties);
        }

        private void OnUpdated(DeviceWatcher sender, DeviceInformationUpdate device)
        {
            TrackConnection(device.Id, device.Properties);
        }

        private void TrackConnection(string id, IReadOnlyDictionary<string, object> properties)
        {
            object value;
            if (!properties.TryGetValue(ConnectedProperty, out value) || !(value is bool)) return;
            bool connected = (bool)value;
            bool changed;
            lock (gate)
            {
                if (disposed) return;
                bool previous;
                connections.TryGetValue(id, out previous);
                connections[id] = connected;
                changed = previous != connected;
            }
            if (changed) RaiseChanged();
        }

        private void OnRemoved(DeviceWatcher sender, DeviceInformationUpdate device)
        {
            bool connected;
            lock (gate)
            {
                if (disposed) return;
                connections.TryGetValue(device.Id, out connected);
                connections.Remove(device.Id);
            }
            if (connected) RaiseChanged();
        }

        private void RaiseChanged()
        {
            Action handler = Changed;
            if (handler != null) handler();
        }

        public void Dispose()
        {
            lock (gate)
            {
                if (disposed) return;
                disposed = true;
                connections.Clear();
            }
            if (watcher == null) return;
            try
            {
                watcher.Added -= OnAdded;
                watcher.Updated -= OnUpdated;
                watcher.Removed -= OnRemoved;
                DeviceWatcherStatus status = watcher.Status;
                if (status == DeviceWatcherStatus.Started || status == DeviceWatcherStatus.EnumerationCompleted)
                    watcher.Stop();
            }
            catch (InvalidOperationException) { } // The driver may already have stopped it.
            catch (System.Runtime.InteropServices.COMException) { }
            finally { watcher = null; }
        }
    }
}

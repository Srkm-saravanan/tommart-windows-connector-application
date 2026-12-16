namespace Tommart.Sync.Core.Services
{
    public sealed class SingleInstanceGuard : IDisposable
    {
        private readonly Mutex _mutex;
        private bool _hasHandle;

        public SingleInstanceGuard(string mutexName = @"Global\ThomasMartSyncConnector")
        {
            _mutex = new Mutex(initiallyOwned: false, name: mutexName);
        }

        public bool TryAcquire()
        {
            if (_hasHandle)
            {
                return true;
            }

            try
            {
                _hasHandle = _mutex.WaitOne(0, exitContext: false);
            }
            catch (AbandonedMutexException)
            {
                // Previous process terminated abnormally; current instance safely takes ownership.
                _hasHandle = true;
            }

            return _hasHandle;
        }

        public void Dispose()
        {
            if (_hasHandle)
            {
                try
                {
                    _mutex.ReleaseMutex();
                }
                catch
                {
                }

                _hasHandle = false;
            }

            _mutex.Dispose();
        }
    }
}

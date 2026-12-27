using Microsoft.AspNetCore.Mvc.ApplicationParts;

namespace EasyReasy.Plugins
{
    /// <summary>Where the host looks for controllers, put back on dispose as it was when this was made unless what was added is kept.</summary>
    internal sealed class TrialParts : IDisposable
    {
        private readonly ApplicationPartManager _manager;
        private readonly ApplicationPart[] _before;
        private bool _isKept;

        public TrialParts(ApplicationPartManager manager)
        {
            _manager = manager;
            _before = manager.ApplicationParts.ToArray();
        }

        /// <summary>Has what was added stay.</summary>
        public void Keep()
        {
            _isKept = true;
        }

        public void Dispose()
        {
            if (_isKept)
            {
                return;
            }

            _manager.ApplicationParts.Clear();
            foreach (ApplicationPart part in _before)
            {
                _manager.ApplicationParts.Add(part);
            }
        }
    }
}

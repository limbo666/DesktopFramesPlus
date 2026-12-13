using System;
using System.Collections.Generic;
using System.Threading;
using System.Timers;

namespace Desktop_Frames
{
    public class TargetChecker
    {
        private readonly System.Timers.Timer _timer;
        private int _checking;
        private readonly Dictionary<string, Action> _checkActions = new();
        private readonly Dictionary<string, DateTime> _nextFailureReport = new();
        private readonly object _lockObject = new object();

        public TargetChecker(double interval)
        {
            _timer = new System.Timers.Timer(interval);
            _timer.Elapsed += OnTimedEvent;
            Start(); // Start the timer immediately
        }

        public void Start()
        {
            _timer.Start();
        }

        public void Stop()
        {
            _timer.Stop();
        }

        public void AddCheckAction(string key, Action checkAction, bool isFolder)
        {
            if (checkAction == null) return;

            lock (_lockObject)
            {
                if (!_checkActions.ContainsKey(key))
                {
                    _checkActions.Add(key, checkAction);
                }
            }



        }
        public void RemoveCheckAction(string key)
        {
            lock (_lockObject)
            {
                _checkActions.Remove(key);
                _nextFailureReport.Remove(key);
            }
        }

        private void OnTimedEvent(object sender, ElapsedEventArgs e)
        {
            if (Interlocked.Exchange(ref _checking, 1) != 0) return;
            try
            {
                List<KeyValuePair<string, Action>> actionsSnapshot;

                // Create a thread-safe snapshot of the actions
                // lock (_checkActions)
                lock (_lockObject)
                {
                    if (_checkActions.Count == 0)
                        return;

                    actionsSnapshot = new(_checkActions);
                }

                // Execute actions outside the lock to prevent deadlocks
                foreach (var (key, checkAction) in actionsSnapshot)
                {
                    try
                    {
                        checkAction();
                    }
                    catch (Exception actionEx)
                    {
                        ReportFailure(key, actionEx);
                    }
                }
            }
            catch (Exception ex)
            {
                LogManager.LogError(LogManager.LogCategory.BackgroundValidation, "The shortcut validation pass stopped", ex);
            }
            finally
            {
                Volatile.Write(ref _checking, 0);
            }
        }

        private void ReportFailure(string key, Exception ex)
        {
            if (!LogManager.IsEnabled(LogManager.LogLevel.Warn, LogManager.LogCategory.BackgroundValidation)) return;
            var now = DateTime.UtcNow;
            lock (_lockObject)
            {
                if (!_checkActions.ContainsKey(key) ||
                    (_nextFailureReport.TryGetValue(key, out var next) && now < next)) return;
                _nextFailureReport[key] = now.AddMinutes(1);
            }
            LogManager.Log(LogManager.LogLevel.Warn, LogManager.LogCategory.BackgroundValidation,
                $"Could not check shortcut '{key}': {ex.GetType().Name}: {ex.Message}");
        }
    }
}

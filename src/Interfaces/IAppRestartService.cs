namespace VR.WolverineTool.Interfaces
{
    /// <summary>Restarts the app after its data folder changed (moved or restored).</summary>
    public interface IAppRestartService
    {
        /// <summary>Set by the main window.</summary>
        /// <param name="canRestart">Returns false if the user cancelled (unsaved edits).</param>
        /// <param name="saveSession">Keeps window placement, selection and unsaved edits for the next start.</param>
        void Register(Func<bool> canRestart, Action saveSession);

        bool CanRestart();

        /// <summary>Save the session, start the new instance ~3 s after this one has exited, shut down.</summary>
        void Restart();
    }
}
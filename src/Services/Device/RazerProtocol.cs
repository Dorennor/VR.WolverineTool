using VR.WolverineTool.Helpers;
using VR.WolverineTool.Interfaces;
using VR.WolverineTool.Models.Device;

namespace VR.WolverineTool.Services.Device
{
    /// <summary>
    /// Request / reply over <see cref="IRazerTransport"/>: send a packet, then poll for the reply with the same
    /// transaction id, class and command (Synapse does the same). With a gate (Xbox mode) a request that the user interrupted
    /// by switching to another window waits and is sent again, so a read or write goes on where it stopped: every command
    /// carries absolute values, repeating one is harmless. Not thread-safe: one caller at a time, except <see cref="Stop"/>.
    /// </summary>
    public class RazerProtocol
    {
        private const int Attempts = 3;
        private const int PollsPerAttempt = 25;
        private const int GateCheckMs = 100;

        private readonly IRazerTransport transport;
        private readonly TimeSpan pollDelay;
        private readonly IForegroundGate? gate;
        private byte transactionId;
        private volatile bool stopped;

        public RazerProtocol(IRazerTransport transport, TimeSpan pollDelay, IForegroundGate? gate = null)
        {
            this.transport = transport;
            this.pollDelay = pollDelay;
            this.gate = gate;
        }

        private bool GateIsClosed => this.gate is { IsOpen: false };

        /// <summary>Ends a wait for the foreground; from now on nothing is sent.</summary>
        public void Stop()
        {
            this.stopped = true;
        }

        /// <summary>The reply, or null when the controller didn't answer (or Windows refused the report).</summary>
        public RazerResponse? Get(RazerCommand command, params byte[] arguments)
        {
            if (!command.IsGet)
                throw new InvalidOperationException($"{command} is not a get command");

            return this.Transact(command, arguments);
        }

        /// <summary>Like <see cref="Get"/>, for the profile settings in <see cref="RazerCommands.Writable"/> only.</summary>
        public RazerResponse? Set(RazerCommand command, params byte[] arguments)
        {
            if (!RazerCommands.Writable.Contains(command))
                throw new InvalidOperationException($"{command} is not an allowed set command");

            return this.Transact(command, arguments);
        }

        private RazerResponse? Transact(RazerCommand command, byte[] arguments)
        {
            var attempt = 0;

            while (attempt < Attempts)
            {
                if (!this.WaitForGate())
                    return null;

                var id = this.NextTransactionId();

                if (!this.transport.SetFeature(RazerPacket.Build(id, command, arguments)))
                    return null;

                var interrupted = false;

                for (var poll = 0; poll < PollsPerAttempt && !interrupted && !this.stopped; poll++)
                {
                    if (this.pollDelay > TimeSpan.Zero)
                        Thread.Sleep(this.pollDelay);

                    var buffer = RazerPacket.NewReadBuffer();

                    if (!this.transport.GetFeature(buffer))
                        return null;

                    if (RazerPacket.Match(buffer, id, command) is { } response)
                        return response;

                    interrupted = this.GateIsClosed;
                }

                // The controller wasn't silent, Windows just didn't pass its reply on.
                if (!interrupted)
                    attempt++;
            }

            return null;
        }

        private bool WaitForGate()
        {
            while (!this.stopped && this.GateIsClosed)
                Thread.Sleep(GateCheckMs);

            return !this.stopped;
        }

        /// <summary>1..31, like Synapse.</summary>
        private byte NextTransactionId()
        {
            this.transactionId = (byte)((this.transactionId % 31) + 1);

            return this.transactionId;
        }
    }
}

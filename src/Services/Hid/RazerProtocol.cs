using WolverineTool.Helpers;
using WolverineTool.Interfaces;
using WolverineTool.Models.Device;

namespace WolverineTool.Services.Hid
{
    /// <summary>
    /// Request / reply over <see cref="IRazerTransport"/>: send a packet, then poll for the reply with the same
    /// transaction id, class and command (Synapse does the same). Not thread-safe: one caller at a time.
    /// </summary>
    public class RazerProtocol
    {
        private const int Attempts = 3;
        private const int PollsPerAttempt = 25;

        private readonly IRazerTransport transport;
        private readonly TimeSpan pollDelay;
        private byte transactionId;

        public RazerProtocol(IRazerTransport transport, TimeSpan pollDelay)
        {
            this.transport = transport;
            this.pollDelay = pollDelay;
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
            for (var attempt = 0; attempt < Attempts; attempt++)
            {
                var id = this.NextTransactionId();

                if (!this.transport.SetFeature(RazerPacket.Build(id, command, arguments)))
                    return null;

                for (var poll = 0; poll < PollsPerAttempt; poll++)
                {
                    if (this.pollDelay > TimeSpan.Zero)
                        Thread.Sleep(this.pollDelay);

                    var buffer = RazerPacket.NewReadBuffer();

                    if (!this.transport.GetFeature(buffer))
                        return null;

                    if (RazerPacket.Match(buffer, id, command) is { } response)
                        return response;
                }
            }

            return null;
        }

        /// <summary>1..31, like Synapse.</summary>
        private byte NextTransactionId()
        {
            this.transactionId = (byte)((this.transactionId % 31) + 1);

            return this.transactionId;
        }
    }
}

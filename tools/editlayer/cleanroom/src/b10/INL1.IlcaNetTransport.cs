namespace INL1
{
    public partial class IlcaNetTransport : global::INL1.IlcaNetBase
    {
        // Sends the written packet to every other station of the session.
        // Returns the number of bytes sent, or a negative IlcaNetTransportErrorEnum value.
        // notStrict is for packets that are repeated all the time: a station that cannot take
        // one right now must not keep the others from getting it.
        protected virtual int SendCore(global::INL1.PacketWriter pw, global::INL1.IlcaNetPacketType type, bool notStrict = false)
        {
            int refusal = CheckSessionUsable();
            if (refusal == 0)
                refusal = CheckPacketSendable(pw, type);
            if (refusal != 0)
                return refusal;

            byte[] data = pw.UserDataBuffRef();
            uint size = pw.UserDataSizeNow();

            if (type == global::INL1.IlcaNetPacketType.UnReliable)
                return FinishUnreliableSend(global::PiaPluginTransport.Unreliable.SendToAll(myPort, data, size), size);

            // Ask everybody first, so that a full queue does not leave the packet with only some of them.
            if (!notStrict)
            {
                for (int station = 0; station < MaxGamers; station++)
                {
                    ulong target = ValidityConstantID[station];
                    if (IsSomebodyElse(target) && global::PiaPluginTransport.Reliable.ReadySend(myPort, target, size).IsFailure())
                        return (int)global::INL1.IlcaNetTransportErrorEnum.SendSocketBufferFull;
                }
            }

            for (int station = 0; station < MaxGamers; station++)
            {
                ulong target = ValidityConstantID[station];
                if (!IsSomebodyElse(target))
                    continue;

                bool failed = global::PiaPluginTransport.Reliable.Send(myPort, target, data, size).IsFailure();
                if (failed && !notStrict)
                    return (int)global::INL1.IlcaNetTransportErrorEnum.SendSocketResultFailure;
            }

            return (int)size;
        }

        // Sends the written packet to one station.
        // Returns the number of bytes sent, or a negative IlcaNetTransportErrorEnum value.
        public virtual int SendTo(global::INL1.PacketWriter pw, global::INL1.IlcaNetPacketType type, int sendStationIndex)
        {
            int refusal = CheckSessionUsable();
            if (refusal != 0)
                return refusal;

            if (sendStationIndex == thisStationIndex)
                return (int)global::INL1.IlcaNetTransportErrorEnum.SendToSelf;

            // Ours: an index outside the table is answered like an empty seat, not with an exception.
            bool inTable = sendStationIndex >= 0 && sendStationIndex < ValidityConstantID.Length;
            ulong target = inTable ? ValidityConstantID[sendStationIndex] : 0UL;
            if (target == 0UL)
                return (int)global::INL1.IlcaNetTransportErrorEnum.InvalidStationIndex;

            refusal = CheckPacketSendable(pw, type);
            if (refusal != 0)
                return refusal;

            byte[] data = pw.UserDataBuffRef();
            uint size = pw.UserDataSizeNow();

            if (type == global::INL1.IlcaNetPacketType.UnReliable)
                return FinishUnreliableSend(global::PiaPluginTransport.Unreliable.Send(myPort, target, data, size), size);

            global::PiaPlugin.Result ready = global::PiaPluginTransport.Reliable.ReadySend(myPort, target, size);
            if (ready.IsFailure())
            {
                EndSessionIfLost(ready);
                return (int)global::INL1.IlcaNetTransportErrorEnum.SendSocketBufferFull;
            }

            // A failure here is only reported to the caller, it does not end the session.
            if (global::PiaPluginTransport.Reliable.Send(myPort, target, data, size).IsFailure())
                return (int)global::INL1.IlcaNetTransportErrorEnum.SendSocketResultFailure;

            return (int)size;
        }

        // Fetches one waiting packet into the reader, reliable ones first.
        // Returns the number of bytes to read, 0 when nothing is waiting,
        // or a negative IlcaNetTransportErrorEnum value.
        public virtual int Recv(ref global::INL1.PacketReader pr)
        {
            int refusal = CheckSessionUsable();
            if (refusal != 0)
                return refusal;

            // Also when nothing arrives, so that nobody reads the previous packet a second time.
            pr.Reset();

            bool reliable = global::PiaPluginTransport.Reliable.ReadyReceive(myPort).IsSuccess();
            ulong sender;
            uint size;
            global::PiaPlugin.Result received = reliable
                ? global::PiaPluginTransport.Reliable.Receive(myPort, out sender, pr.UserDataBuffRef(), out size)
                : global::PiaPluginTransport.Unreliable.Receive(myPort, out sender, pr.UserDataBuffRef(), out size);

            if (received.IsFailure())
            {
                if (!reliable && received.resultValue == global::PiaPlugin.ResultValue.ResultNoData)
                    return 0;

                // A reliable packet that does not fit stays at the head of the queue and blocks all
                // that follow, so the session is given up however mild the failure claims to be.
                if (reliable && received.resultValue == global::PiaPlugin.ResultValue.ResultBufferShortage)
                {
                    EmergencyCall(received);
                    return (int)global::INL1.IlcaNetTransportErrorEnum.RecvCrash;
                }

                EndSessionIfLost(received);
                return (int)global::INL1.IlcaNetTransportErrorEnum.RecvSocketResultFailure;
            }

            pr.FromStationIndexSet(global::INL1.IlcaNetNative.INLpiaSessionGetStationIndex(sender));
            pr.RecvTotalBytesSet(size);
            pr.PacketTypeSet(reliable ? global::INL1.IlcaNetPacketType.Reliable : global::INL1.IlcaNetPacketType.UnReliable);
            return pr.RemainBytes();
        }

        // 0 when there is a session with somebody else in it, otherwise the error to return.
        private int CheckSessionUsable()
        {
            if (!isNetStationInitialized || thisStationIndex < 0)
                return (int)global::INL1.IlcaNetTransportErrorEnum.NotSessionInitialized;
            if (nowStationNumber < 2)
                return (int)global::INL1.IlcaNetTransportErrorEnum.AloneSession;
            return 0;
        }

        // 0 when the packet can go out as the wanted type, otherwise the error to return.
        private static int CheckPacketSendable(global::INL1.PacketWriter pw, global::INL1.IlcaNetPacketType type)
        {
            switch (type)
            {
                case global::INL1.IlcaNetPacketType.Reliable:
                    return 0;
                case global::INL1.IlcaNetPacketType.UnReliable:
                    // The writer's capacity counts, not what is in it: a big writer is meant for reliable packets.
                    return pw.UserDataSizeMax() > global::INL1.IlcaNetPacket.UserDataMaxUn
                        ? (int)global::INL1.IlcaNetTransportErrorEnum.PacketWriterReNotUseUn
                        : 0;
                default:
                    return (int)global::INL1.IlcaNetTransportErrorEnum.InvalidIlcaNetPacketType;
            }
        }

        // The table has 0 for an empty seat.
        private static bool IsSomebodyElse(ulong constantId)
        {
            return constantId != 0UL && constantId != thisStationConstantID;
        }

        private int FinishUnreliableSend(global::PiaPlugin.Result sent, uint size)
        {
            if (sent.IsSuccess())
                return (int)size;

            EndSessionIfLost(sent);
            return (int)global::INL1.IlcaNetTransportErrorEnum.SendSocketResultFailure;
        }

        // Shuts the session down after a failure it cannot recover from; milder ones are left to the caller.
        private void EndSessionIfLost(global::PiaPlugin.Result failure)
        {
            if (failure.handlingType >= global::PiaPlugin.HandlingType.Cleanup)
                EmergencyCall(failure);
        }
    }
}

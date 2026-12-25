// Clean-room implementation (batch 10, c3) of the two DeserializeBinary parsers nested in INL1.IlcaNetServerValidate, written only
// from the clean-room batch 10 spec and the interface file.
// The nested classes are declared partial here; the host's nested declarations must be partial as well.

namespace INL1
{
    public partial class IlcaNetServerValidate : global::INL1.IlcaNetServer
    {
        public partial class CheckResponse
        {
            // Big-endian reply of the validation server. No length checks (shipped).
            public static global::INL1.IlcaNetServerValidate.CheckResponse DeserializeBinary(byte[] data)
            {
                global::INL1.IlcaNetServerValidate.CheckResponse response = new global::INL1.IlcaNetServerValidate.CheckResponse();
                response.success = data[0];
                if (response.success == 2)
                {
                    return response;
                }

                response.ROMVersion = (ushort)((data[1] << 8) | data[2]);
                response.GameMode = (ushort)((data[3] << 8) | data[4]);
                response.DataNum = (ushort)((data[5] << 8) | data[6]);

                response.DataResult = new uint[response.DataNum];
                for (int k = 0; k < response.DataNum; k++)
                {
                    int offset = 7 + 4 * k;
                    response.DataResult[k] = ((uint)data[offset] << 24)
                                           | ((uint)data[offset + 1] << 16)
                                           | ((uint)data[offset + 2] << 8)
                                           | (uint)data[offset + 3];
                }

                if (response.success == 0)
                {
                    response.Signature = new byte[global::INL1.IlcaNetServerValidate.SignatureSize];
                    global::System.Array.Copy(data, 7 + 4 * response.DataNum, response.Signature, 0,
                        (int)global::INL1.IlcaNetServerValidate.SignatureSize);
                }
                return response;
            }
        }

        public partial class PublicKeyResponse
        {
            // Version (big-endian 16-bit) then the 392-byte BASE64 key. No length checks (shipped).
            public static global::INL1.IlcaNetServerValidate.PublicKeyResponse DeserializeBinary(byte[] data)
            {
                global::INL1.IlcaNetServerValidate.PublicKeyResponse response = new global::INL1.IlcaNetServerValidate.PublicKeyResponse();
                response.PublicKeyVersion = (ushort)((data[0] << 8) | data[1]);
                response.PublicKeyValueBASE64 = new byte[global::INL1.IlcaNetServerValidate.PublicKeySizeBASE64];
                global::System.Array.Copy(data, 2, response.PublicKeyValueBASE64, 0,
                    (int)global::INL1.IlcaNetServerValidate.PublicKeySizeBASE64);
                return response;
            }
        }
    }
}

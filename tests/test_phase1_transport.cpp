#include "../src/security/CryptoPrimitives.hpp"
#include "../src/security/PrivacyMasker.hpp"
#include "../src/transport/AdbPacket.hpp"
#include "../src/transport/MdnsPacket.hpp"
#include "../src/transport/Stp3Protocol.hpp"
#include "../src/transport/QrCodeEncoder.hpp"
#include "../src/transport/SessionFsm.hpp"
#include "../src/transport/DeviceProfiler.hpp"
#include "../src/transport/ConfigSyncManifest.hpp"
#include <cstring>
#include <filesystem>
#include <iostream>

using namespace syncframe::security;
using namespace syncframe::transport;
static int gPass=0, gFail=0;
static void check(bool c, const std::string& l) { if (c) { ++gPass; std::cout << "  [PASS] " << l << "\n"; } else { ++gFail; std::cerr << "  [FAIL] " << l << "\n"; } }

int main() {
    auto h = CryptoPrimitives::sha256("abc");
    check(CryptoPrimitives::toHex(h.data(), h.size()) == "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad", "SHA-256 NIST vector");
    const std::string k="Jefe", m="what do ya want for nothing?";
    auto mac = CryptoPrimitives::hmacSha256(reinterpret_cast<const uint8_t*>(k.data()), k.size(), reinterpret_cast<const uint8_t*>(m.data()), m.size());
    check(CryptoPrimitives::toHex(mac.data(), mac.size()) == "5bdcc146bf60754e6a042426089575c75a003f089d2739839dec58b964ec3843", "HMAC-SHA256 RFC 4231");
    auto okm = CryptoPrimitives::hkdfSha256({1,2,3,4}, {5,6}, {'S','F','3'}, 32);
    check(okm.size()==32, "HKDF-SHA256 32B");
    std::array<uint8_t,32> sec{}; std::memcpy(sec.data(), okm.data(), 32);
    auto sas = CryptoPrimitives::deriveSas6Digits(sec);
    check(sas.size()==7 && sas[3]==' ', "SAS-6 (" + sas + ")");
    const std::string samp = "SyncFrame-Phase1-ZeroAdb!";
    auto b64 = CryptoPrimitives::base64Encode(reinterpret_cast<const uint8_t*>(samp.data()), samp.size());
    auto dec = CryptoPrimitives::base64Decode(b64);
    check(std::string(dec.begin(), dec.end()) == samp, "Base64 round-trip");
    check(CryptoPrimitives::crc32c(reinterpret_cast<const uint8_t*>("123456789"), 9) == 0xE3069283u, "CRC32C standard");
    auto masked = PrivacyMasker::redact("192.168.1.42 pairing_code=482910 token=abcdef0123456789abcdef0123456789");
    check(masked.find("192.168.x.x")!=std::string::npos && masked.find("482910")==std::string::npos, "PrivacyMasker");
    auto pkt = AdbWire::makePacket(AdbCommand::CNXN, kAdbVersion, kAdbMaxPayload, "host::features=shell_v2", true);
    auto raw = AdbWire::serialize(pkt); AdbHeader hdr{};
    check(AdbWire::parseHeader(raw.data(), raw.size(), hdr) && AdbWire::verifyPayload(hdr, std::vector<uint8_t>(raw.begin()+24, raw.end()), false), "ADB CNXN wire");
    auto stls = AdbWire::serialize(AdbWire::makePacket(AdbCommand::STLS, kAdbStlsVersion, 0)); AdbHeader sh{};
    check(AdbWire::parseHeader(stls.data(), stls.size(), sh) && sh.arg0==kAdbStlsVersion, "ADB STLS packet");
    auto sr = AdbWire::makeSyncRequest("SEND", "/sdcard/Download/t.txt,33188");
    check(sr.size()==8+28 && std::memcmp(sr.data(),"SEND",4)==0, "ADB SYNC SEND");
    auto q = MdnsPacket::buildPtrQuery({"_adb-tls-connect._tcp.local", "_adb-tls-pairing._tcp.local"});
    check(q.size()>30 && q[5]==2, "mDNS PTR query");
    std::vector<uint8_t> resp = {
        0,0, 0x84,0x00, 0,0, 0,2, 0,0, 0,1,
        16,'_','a','d','b','-','t','l','s','-','c','o','n','n','e','c','t', 4,'_','t','c','p', 5,'l','o','c','a','l', 0,
        0,12, 0,1, 0,0,0,120, 0,11, 8,'a','d','b','-','p','o','c','o', 0xC0, 12,
        0xC0, 51, 0,33, 0,1, 0,0,0,120, 0,18, 0,0, 0,0, 0xA1,0x12, 4,'p','o','c','o', 5,'l','o','c','a','l', 0,
        0xC0, 80, 0,1, 0,1, 0,0,0,120, 0,4, 192,168,1,77
    };
    auto svcs = MdnsPacket::parseResponse(resp.data(), resp.size());
    check(svcs.size()==1 && svcs[0].ipv4=="192.168.1.77" && svcs[0].port==41234, "mDNS parser");
    Stp3Frame f1{Stp3Channel::Control, Stp3FlagEncrypted, 7, 42, {'H','I'}}, f2{Stp3Channel::File, 0, 9, 43, {1,2,3}};
    auto b1=Stp3Codec::encode(f1), b2=Stp3Codec::encode(f2);
    Stp3StreamDecoder sd; uint8_t junk[3]={0xDE,0xAD,0xBE}; sd.feed(junk,3); sd.feed(b1.data(),10);
    Stp3Frame out; check(!sd.popFrame(out), "STP/3 partial wait");
    sd.feed(b1.data()+10, b1.size()-10); sd.feed(b2.data(), b2.size());
    check(sd.popFrame(out) && out.sequence==42 && out.payload==f1.payload, "STP/3 frame 1 resync");
    check(sd.popFrame(out) && out.sequence==43 && out.payload==f2.payload, "STP/3 frame 2");
    auto qr = QrCodeEncoder::encodeText("WIFI:T:ADB;S:SyncFrame-7A2F;P:482910;;");
    check(qr.size>=29 && qr.get(0,0) && qr.get(3,3) && !qr.get(1,1), "QR encoder");
    SessionFsm fsm; fsm.transitionTo(SessionState::Reconnecting,"1"); int d1=fsm.nextReconnectBackoffMs();
    fsm.transitionTo(SessionState::Reconnecting,"2"); int d2=fsm.nextReconnectBackoffMs();
    check(d2>d1 && d2<=15000, "SessionFSM backoff");
    auto prof = DeviceProfiler::profileFromGetProp("[ro.product.manufacturer]: [Xiaomi]\n[ro.build.version.sdk]: [37]\n[ro.soc.model]: [SM7475-AB]\n");
    check(prof.isXiaomi && prof.sdkInt==37 && prof.supportsFlexDisplay, "DeviceProfiler");
    SyncConfigData c; c.graphicsMode="Balanced"; c.lastDevicePort=39991;
    std::string cp="/tmp/sf2_cfg_t.json"; bool sv=ConfigSyncManifest::saveAtomic(cp, c);
    SyncConfigData cl; bool ld=ConfigSyncManifest::load(cp, cl); std::filesystem::remove(cp);
    check(sv && ld && cl.graphicsMode=="Balanced" && cl.lastDevicePort==39991, "ConfigSyncManifest");
    std::cout << "=== Phase 1 Tests: " << gPass << " passed, " << gFail << " failed ===\n";
    return gFail==0 ? 0 : 1;
}

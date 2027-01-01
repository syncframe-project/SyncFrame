#include "QrCodeEncoder.hpp"
#include <cmath>
#include <algorithm>
#include <cstdlib>

namespace syncframe::transport {
namespace {
uint8_t gfMul(uint8_t x, uint8_t y) {
    uint8_t z = 0;
    for (int i=7; i>=0; --i) { z = static_cast<uint8_t>((z<<1) ^ ((z>>7)*0x11Du)); z ^= static_cast<uint8_t>(((y>>i)&1u)*x); }
    return z;
}
std::vector<uint8_t> rsRem(const std::vector<uint8_t>& data, int ecLen) {
    std::vector<uint8_t> div(ecLen, 0); div.back() = 1; uint8_t root = 1;
    for (int i=0; i<ecLen; ++i) {
        for (int j=0; j<ecLen; ++j) { div[j] = gfMul(div[j], root); if (j+1<ecLen) div[j] ^= div[j+1]; }
        root = gfMul(root, 2);
    }
    std::vector<uint8_t> rem(ecLen, 0);
    for (uint8_t b : data) {
        uint8_t f = b ^ rem[0]; rem.erase(rem.begin()); rem.push_back(0);
        for (int j=0; j<ecLen; ++j) rem[j] ^= gfMul(div[j], f);
    }
    return rem;
}
struct VSpec { int ver, dataCap, ecBlk, blocks, align; };
constexpr VSpec kSpecs[6] = { {1,16,10,1,0}, {2,28,16,1,18}, {3,44,26,1,22}, {4,64,18,2,26}, {5,86,24,2,30}, {6,108,16,4,34} };
void setF(std::vector<uint8_t>& m, std::vector<uint8_t>& f, int sz, int x, int y, bool dark) {
    if (x<0||y<0||x>=sz||y>=sz) return;
    size_t i = static_cast<size_t>(y)*sz+x; m[i]=dark?1:0; f[i]=1;
}
void finder(std::vector<uint8_t>& m, std::vector<uint8_t>& f, int sz, int cx, int cy) {
    for (int dy=-4; dy<=4; ++dy) for (int dx=-4; dx<=4; ++dx) { int d=std::max(std::abs(dx),std::abs(dy)); setF(m,f,sz,cx+dx,cy+dy,d!=2&&d!=4); }
}
void align(std::vector<uint8_t>& m, std::vector<uint8_t>& f, int sz, int cx, int cy) {
    for (int dy=-2; dy<=2; ++dy) for (int dx=-2; dx<=2; ++dx) setF(m,f,sz,cx+dx,cy+dy,std::max(std::abs(dx),std::abs(dy))!=1);
}
void fmt(std::vector<uint8_t>& m, std::vector<uint8_t>& f, int sz, int mask) {
    int data = mask, rem = data;
    for (int i=0; i<10; ++i) rem = (rem<<1) ^ ((rem>>9)*0x537);
    int bits = ((data<<10)|rem) ^ 0x5412;
    for (int i=0;i<=5;++i) setF(m,f,sz,8,i,((bits>>i)&1)!=0);
    setF(m,f,sz,8,7,((bits>>6)&1)!=0); setF(m,f,sz,8,8,((bits>>7)&1)!=0); setF(m,f,sz,7,8,((bits>>8)&1)!=0);
    for (int i=9;i<15;++i) setF(m,f,sz,14-i,8,((bits>>i)&1)!=0);
    for (int i=0;i<8;++i) setF(m,f,sz,sz-1-i,8,((bits>>i)&1)!=0);
    for (int i=8;i<15;++i) setF(m,f,sz,8,sz-15+i,((bits>>i)&1)!=0);
    setF(m,f,sz,8,sz-8,true);
}
}
QrMatrix QrCodeEncoder::encodeText(const std::string& text) {
    int ch = 5;
    for (int i=0;i<6;++i) if (static_cast<int>(text.size())+2 <= kSpecs[i].dataCap) { ch=i; break; }
    const VSpec& sp = kSpecs[ch]; const int sz = sp.ver*4 + 17;
    std::vector<uint8_t> bits;
    auto pb = [&](uint32_t v, int n) { for (int i=n-1;i>=0;--i) bits.push_back(static_cast<uint8_t>((v>>i)&1u)); };
    size_t nb = std::min<size_t>(text.size(), static_cast<size_t>(sp.dataCap-2));
    pb(4,4); pb(static_cast<uint32_t>(nb),8);
    for (size_t i=0;i<nb;++i) pb(static_cast<uint8_t>(text[i]),8);
    int tb = std::min(4, sp.dataCap*8 - static_cast<int>(bits.size()));
    for (int i=0;i<tb;++i) bits.push_back(0);
    while (bits.size()%8) bits.push_back(0);
    std::vector<uint8_t> cw;
    for (size_t i=0;i<bits.size();i+=8) { uint8_t b=0; for (int k=0;k<8;++k) b=static_cast<uint8_t>((b<<1)|bits[i+k]); cw.push_back(b); }
    uint8_t pad[2]={0xEC,0x11}; int pi=0; while (static_cast<int>(cw.size())<sp.dataCap) cw.push_back(pad[pi++&1]);
    int bLen = sp.dataCap/sp.blocks;
    std::vector<std::vector<uint8_t>> db(sp.blocks), eb(sp.blocks);
    for (int b=0;b<sp.blocks;++b) { db[b].assign(cw.begin()+b*bLen, cw.begin()+(b+1)*bLen); eb[b]=rsRem(db[b], sp.ecBlk); }
    std::vector<uint8_t> inter;
    for (int i=0;i<bLen;++i) for (int b=0;b<sp.blocks;++b) inter.push_back(db[b][i]);
    for (int i=0;i<sp.ecBlk;++i) for (int b=0;b<sp.blocks;++b) inter.push_back(eb[b][i]);
    std::vector<uint8_t> m(sz*sz,0), f(sz*sz,0);
    for (int i=0;i<sz;++i) { setF(m,f,sz,6,i,(i%2)==0); setF(m,f,sz,i,6,(i%2)==0); }
    finder(m,f,sz,3,3); finder(m,f,sz,sz-4,3); finder(m,f,sz,3,sz-4);
    if (sp.align>0) align(m,f,sz,sp.align,sp.align);
    fmt(m,f,sz,0);
    size_t bi=0, tot=inter.size()*8;
    for (int r=sz-1;r>=1;r-=2) {
        if (r==6) r=5;
        for (int v=0;v<sz;++v) for (int j=0;j<2;++j) {
            int x=r-j, y=(((r+1)&2)==0)?(sz-1-v):v; size_t idx=static_cast<size_t>(y)*sz+x;
            if (!f[idx] && bi<tot) { m[idx]=((inter[bi>>3]>>(7-(bi&7)))&1u)?1:0; ++bi; }
        }
    }
    for (int y=0;y<sz;++y) for (int x=0;x<sz;++x) { size_t idx=static_cast<size_t>(y)*sz+x; if (!f[idx] && ((x+y)%2)==0) m[idx]^=1; }
    fmt(m,f,sz,0);
    return QrMatrix{sz, std::move(m)};
}
} // namespace syncframe::transport

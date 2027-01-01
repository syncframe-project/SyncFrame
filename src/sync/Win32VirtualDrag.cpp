#include "Win32VirtualDrag.hpp"

#ifdef _WIN32
#ifndef NOMINMAX
#define NOMINMAX
#endif
#include <windows.h>
#include <ole2.h>
#include <shlobj.h>
#include <shlwapi.h>
#include <atomic>
#include <cstring>

namespace syncframe::sync {

namespace {

class SimpleDropSource final : public IDropSource {
public:
    HRESULT STDMETHODCALLTYPE QueryInterface(REFIID riid, void** ppv) override {
        if (!ppv) return E_POINTER;
        if (riid == IID_IUnknown || riid == IID_IDropSource) { *ppv = static_cast<IDropSource*>(this); AddRef(); return S_OK; }
        *ppv = nullptr; return E_NOINTERFACE;
    }
    ULONG STDMETHODCALLTYPE AddRef() override { return ++m_ref; }
    ULONG STDMETHODCALLTYPE Release() override { ULONG r = --m_ref; if (r == 0) delete this; return r; }
    HRESULT STDMETHODCALLTYPE QueryContinueDrag(BOOL fEscapePressed, DWORD grfKeyState) override {
        if (fEscapePressed) return DRAGDROP_S_CANCEL;
        if (!(grfKeyState & MK_LBUTTON)) return DRAGDROP_S_DROP;
        return S_OK;
    }
    HRESULT STDMETHODCALLTYPE GiveFeedback(DWORD) override { return DRAGDROP_S_USEDEFAULTCURSORS; }
private:
    std::atomic<ULONG> m_ref{1};
};

class SimpleEnumFormatEtc final : public IEnumFORMATETC {
public:
    SimpleEnumFormatEtc(const FORMATETC* fmts, ULONG count) : m_count(count) {
        m_fmts = new FORMATETC[count];
        std::memcpy(m_fmts, fmts, sizeof(FORMATETC) * count);
    }
    ~SimpleEnumFormatEtc() { delete[] m_fmts; }
    HRESULT STDMETHODCALLTYPE QueryInterface(REFIID riid, void** ppv) override {
        if (!ppv) return E_POINTER;
        if (riid == IID_IUnknown || riid == IID_IEnumFORMATETC) { *ppv = static_cast<IEnumFORMATETC*>(this); AddRef(); return S_OK; }
        *ppv = nullptr; return E_NOINTERFACE;
    }
    ULONG STDMETHODCALLTYPE AddRef() override { return ++m_ref; }
    ULONG STDMETHODCALLTYPE Release() override { ULONG r = --m_ref; if (r == 0) delete this; return r; }
    HRESULT STDMETHODCALLTYPE Next(ULONG celt, FORMATETC* rgelt, ULONG* pceltFetched) override {
        if (!rgelt) return E_POINTER;
        ULONG copied = 0;
        while (copied < celt && m_idx < m_count) rgelt[copied++] = m_fmts[m_idx++];
        if (pceltFetched) *pceltFetched = copied;
        return (copied == celt) ? S_OK : S_FALSE;
    }
    HRESULT STDMETHODCALLTYPE Skip(ULONG celt) override { m_idx = (m_idx + celt <= m_count) ? (m_idx + celt) : m_count; return (m_idx < m_count) ? S_OK : S_FALSE; }
    HRESULT STDMETHODCALLTYPE Reset() override { m_idx = 0; return S_OK; }
    HRESULT STDMETHODCALLTYPE Clone(IEnumFORMATETC** ppenum) override {
        if (!ppenum) return E_POINTER;
        auto* c = new SimpleEnumFormatEtc(m_fmts, m_count); c->m_idx = m_idx; *ppenum = c; return S_OK;
    }
private:
    std::atomic<ULONG> m_ref{1};
    FORMATETC* m_fmts = nullptr;
    ULONG m_count = 0, m_idx = 0;
};

class VirtualFileDataObject final : public IDataObject {
public:
    VirtualFileDataObject(const QList<VirtualDragItem>& items, std::function<bool(const QString&, QByteArray&)> fetcher)
        : m_items(items), m_fetcher(std::move(fetcher)) {
        m_cfDescriptor = static_cast<CLIPFORMAT>(RegisterClipboardFormatW(CFSTR_FILEDESCRIPTORW));
        m_cfContents   = static_cast<CLIPFORMAT>(RegisterClipboardFormatW(CFSTR_FILECONTENTS));
        m_formats[0] = { m_cfDescriptor, nullptr, DVASPECT_CONTENT, -1, TYMED_HGLOBAL };
        m_formats[1] = { m_cfContents,   nullptr, DVASPECT_CONTENT, -1, TYMED_ISTREAM };
    }
    HRESULT STDMETHODCALLTYPE QueryInterface(REFIID riid, void** ppv) override {
        if (!ppv) return E_POINTER;
        if (riid == IID_IUnknown || riid == IID_IDataObject) { *ppv = static_cast<IDataObject*>(this); AddRef(); return S_OK; }
        *ppv = nullptr; return E_NOINTERFACE;
    }
    ULONG STDMETHODCALLTYPE AddRef() override { return ++m_ref; }
    ULONG STDMETHODCALLTYPE Release() override { ULONG r = --m_ref; if (r == 0) delete this; return r; }
    HRESULT STDMETHODCALLTYPE QueryGetData(FORMATETC* pfe) override {
        if (!pfe) return E_INVALIDARG;
        if (pfe->cfFormat == m_cfDescriptor && (pfe->tymed & TYMED_HGLOBAL)) return S_OK;
        if (pfe->cfFormat == m_cfContents && (pfe->tymed & TYMED_ISTREAM)) return S_OK;
        return DV_E_FORMATETC;
    }
    HRESULT STDMETHODCALLTYPE GetData(FORMATETC* pfe, STGMEDIUM* pmed) override {
        if (!pfe || !pmed) return E_INVALIDARG;
        std::memset(pmed, 0, sizeof(STGMEDIUM));
        if (pfe->cfFormat == m_cfDescriptor && (pfe->tymed & TYMED_HGLOBAL)) {
            const size_t n = static_cast<size_t>(m_items.size());
            HGLOBAL hMem = GlobalAlloc(GMEM_MOVEABLE | GMEM_ZEROINIT, sizeof(UINT) + n * sizeof(FILEDESCRIPTORW));
            if (!hMem) return E_OUTOFMEMORY;
            auto* fg = static_cast<FILEGROUPDESCRIPTORW*>(GlobalLock(hMem));
            fg->cItems = static_cast<UINT>(n);
            for (size_t i = 0; i < n; ++i) {
                const auto& it = m_items[static_cast<int>(i)];
                FILEDESCRIPTORW& fd = fg->fgd[i];
                fd.dwFlags = FD_ATTRIBUTES | FD_PROGRESSUI;
                fd.dwFileAttributes = FILE_ATTRIBUTE_NORMAL;
                if (it.sizeBytes >= 0) {
                    fd.dwFlags |= FD_FILESIZE;
                    fd.nFileSizeHigh = static_cast<DWORD>((static_cast<uint64_t>(it.sizeBytes) >> 32) & 0xFFFFFFFFu);
                    fd.nFileSizeLow  = static_cast<DWORD>(static_cast<uint64_t>(it.sizeBytes) & 0xFFFFFFFFu);
                }
                QString winRel = it.relativeName;
                winRel.replace('/', '\\');
                std::wstring ws = winRel.toStdWString();
                wcsncpy_s(fd.cFileName, ws.c_str(), _TRUNCATE);
            }
            GlobalUnlock(hMem);
            pmed->tymed = TYMED_HGLOBAL;
            pmed->hGlobal = hMem;
            return S_OK;
        }
        if (pfe->cfFormat == m_cfContents && (pfe->tymed & TYMED_ISTREAM)) {
            int idx = pfe->lindex;
            if (idx < 0 || idx >= m_items.size()) return DV_E_LINDEX;
            QByteArray data;
            if (!m_fetcher || !m_fetcher(m_items[idx].remotePath, data)) return E_FAIL;
            IStream* stream = SHCreateMemStream(
                data.isEmpty() ? nullptr : reinterpret_cast<const BYTE*>(data.constData()),
                static_cast<UINT>(data.size()));
            if (!stream) return E_OUTOFMEMORY;
            pmed->tymed = TYMED_ISTREAM;
            pmed->pstm = stream;
            return S_OK;
        }
        return DV_E_FORMATETC;
    }
    HRESULT STDMETHODCALLTYPE GetDataHere(FORMATETC*, STGMEDIUM*) override { return E_NOTIMPL; }
    HRESULT STDMETHODCALLTYPE GetCanonicalFormatEtc(FORMATETC*, FORMATETC* pOut) override { if (pOut) pOut->ptd = nullptr; return E_NOTIMPL; }
    HRESULT STDMETHODCALLTYPE SetData(FORMATETC*, STGMEDIUM*, BOOL) override { return E_NOTIMPL; }
    HRESULT STDMETHODCALLTYPE EnumFormatEtc(DWORD dwDirection, IEnumFORMATETC** ppEnum) override {
        if (!ppEnum) return E_POINTER;
        if (dwDirection != DATADIR_GET) return E_NOTIMPL;
        *ppEnum = new SimpleEnumFormatEtc(m_formats, 2);
        return S_OK;
    }
    HRESULT STDMETHODCALLTYPE DAdvise(FORMATETC*, DWORD, IAdviseSink*, DWORD*) override { return OLE_E_ADVISENOTSUPPORTED; }
    HRESULT STDMETHODCALLTYPE DUnadvise(DWORD) override { return OLE_E_ADVISENOTSUPPORTED; }
    HRESULT STDMETHODCALLTYPE EnumDAdvise(IEnumSTATDATA**) override { return OLE_E_ADVISENOTSUPPORTED; }
private:
    std::atomic<ULONG> m_ref{1};
    QList<VirtualDragItem> m_items;
    std::function<bool(const QString&, QByteArray&)> m_fetcher;
    CLIPFORMAT m_cfDescriptor = 0, m_cfContents = 0;
    FORMATETC m_formats[2]{};
};

} // namespace

bool Win32VirtualDrag::performVirtualDragOut(
    const QList<VirtualDragItem>& items,
    const std::function<bool(const QString& remotePath, QByteArray& outBytes)>& fetchFileBytes) {
    if (items.isEmpty()) return false;
    HRESULT hrInit = OleInitialize(nullptr);
    auto* dataObj = new VirtualFileDataObject(items, fetchFileBytes);
    auto* dropSrc = new SimpleDropSource();
    DWORD effect = DROPEFFECT_NONE;
    HRESULT hr = DoDragDrop(dataObj, dropSrc, DROPEFFECT_COPY, &effect);
    dropSrc->Release();
    dataObj->Release();
    if (SUCCEEDED(hrInit)) OleUninitialize();
    return (hr == DRAGDROP_S_DROP && effect != DROPEFFECT_NONE);
}

} // namespace syncframe::sync
#else
namespace syncframe::sync {
bool Win32VirtualDrag::performVirtualDragOut(const QList<VirtualDragItem>&, const std::function<bool(const QString&, QByteArray&)>&) { return false; }
} // namespace syncframe::sync
#endif

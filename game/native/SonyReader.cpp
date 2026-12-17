#define WIN32_LEAN_AND_MEAN
#define NOMINMAX
#include <windows.h>
#include <setupapi.h>
extern "C" {
#include <hidsdi.h>
}
#include "DualSense.h"

// The local engine polls only XInput. Read the first Sony gamepad collection
// without changing controller mode, exclusive access, LEDs, rumble or mappings.
void sonySample(const ff8nav::SonyInput* input);
namespace {
HANDLE quit=nullptr, worker=nullptr;
HANDLE findPad(USHORT& bytes,USHORT& product) {
    GUID type{};
    HidD_GetHidGuid(&type);
    HDEVINFO list=SetupDiGetClassDevsW(&type,nullptr,nullptr,DIGCF_PRESENT|DIGCF_DEVICEINTERFACE);
    if (list==INVALID_HANDLE_VALUE) return INVALID_HANDLE_VALUE;
    SP_DEVICE_INTERFACE_DATA info{sizeof(info)};
    HANDLE result=INVALID_HANDLE_VALUE;
    for (DWORD i=0; SetupDiEnumDeviceInterfaces(list,nullptr,&type,i,&info); ++i) {
        alignas(SP_DEVICE_INTERFACE_DETAIL_DATA_W) BYTE buffer[4096]{};
        auto detail=reinterpret_cast<SP_DEVICE_INTERFACE_DETAIL_DATA_W*>(buffer);
        detail->cbSize=sizeof(*detail);
        if (!SetupDiGetDeviceInterfaceDetailW(list,&info,detail,sizeof(buffer),nullptr,nullptr)) continue;
        HANDLE device=CreateFileW(detail->DevicePath,0,FILE_SHARE_READ|FILE_SHARE_WRITE,
            nullptr,OPEN_EXISTING,0,nullptr);
        if (device==INVALID_HANDLE_VALUE) continue;
        HIDD_ATTRIBUTES id{sizeof(id)};
        PHIDP_PREPARSED_DATA descriptor=nullptr;
        HIDP_CAPS caps{};
        bool ok=HidD_GetAttributes(device,&id) && ff8nav::sonyDevice(id.VendorID,id.ProductID) &&
            HidD_GetPreparsedData(device,&descriptor) && HidP_GetCaps(descriptor,&caps)==HIDP_STATUS_SUCCESS &&
            caps.UsagePage==1 && caps.Usage==5 &&
            (caps.InputReportByteLength==64 || caps.InputReportByteLength==78 || caps.InputReportByteLength==10);
        if (descriptor) HidD_FreePreparsedData(descriptor);
        CloseHandle(device);
        if (!ok) continue;
        result=CreateFileW(detail->DevicePath,GENERIC_READ,FILE_SHARE_READ|FILE_SHARE_WRITE,
            nullptr,OPEN_EXISTING,FILE_FLAG_OVERLAPPED,nullptr);
        if (result!=INVALID_HANDLE_VALUE) { bytes=caps.InputReportByteLength; product=id.ProductID; break; }
    }
    SetupDiDestroyDeviceInfoList(list);
    return result;
}

DWORD WINAPI listen(void*) {
    HANDLE ready=CreateEventW(nullptr,TRUE,FALSE,nullptr);
    if (!ready) return 0;
    HANDLE events[]={quit,ready};
    while (WaitForSingleObject(quit,0)==WAIT_TIMEOUT) {
        USHORT bytes=0, product=0;
        HANDLE device=findPad(bytes,product);
        if (device!=INVALID_HANDLE_VALUE) {
            while (WaitForSingleObject(quit,0)==WAIT_TIMEOUT) {
                std::uint8_t data[78]{};
                OVERLAPPED pending{};
                pending.hEvent=ready;
                ResetEvent(ready);
                DWORD count=0;
                if (!ReadFile(device,data,bytes,&count,&pending)) {
                    if (GetLastError()!=ERROR_IO_PENDING) break;
                    if (WaitForMultipleObjects(2,events,FALSE,1500)!=WAIT_OBJECT_0+1) {
                        CancelIoEx(device,&pending);
                        GetOverlappedResult(device,&pending,&count,TRUE);
                        break;
                    }
                    if (!GetOverlappedResult(device,&pending,&count,FALSE)) break;
                }
                if (!count) break;
                ff8nav::SonyInput input;
                if (ff8nav::decodeSony(data,count,input,product)) sonySample(&input);
                else if (product==0x0ba0) break; // disconnected adapter
            }
            CloseHandle(device);
            sonySample(nullptr);
        }
        if (WaitForSingleObject(quit,2500)!=WAIT_TIMEOUT) break;
    }
    CloseHandle(ready);
    return 0;
}
}
void startSonyReader() {
    if (worker) return;
    quit=CreateEventW(nullptr,TRUE,FALSE,nullptr);
    if (quit) {
        worker=CreateThread(nullptr,0,listen,nullptr,0,nullptr);
        if (!worker) { CloseHandle(quit); quit=nullptr; }
    }
}
void stopSonyReader() {
    if (!worker) return;
    SetEvent(quit);
    WaitForSingleObject(worker,INFINITE);
    CloseHandle(worker);
    CloseHandle(quit);
    worker=quit=nullptr;
}

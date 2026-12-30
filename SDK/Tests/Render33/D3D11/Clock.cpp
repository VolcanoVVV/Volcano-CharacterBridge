// D3D11 editor-only telemetry for the isolated CharacterBridge replay.
// Timestamps and the enclosing disjoint query live on the render thread.
// No hook or graphics state modification. Never distribute this binary.
#include <d3d11.h>
#include <atomic>
#include <cstdint>
#include "IUnityInterface.h"
#include "IUnityGraphics.h"
#include "IUnityGraphicsD3D11.h"

namespace {
    constexpr int count=16;
    IUnityInterfaces* host;
    ID3D11DeviceContext* context;
    ID3D11Query* range;
    ID3D11Query* times[count];
    std::atomic<int> result{0};
    unsigned seen;
    double us[count];

    template<class T> void Drop(T*& p) {
        if (p) { p->Release(); p=nullptr; }
    }
    void Reset() {
        for (auto& p:times) Drop(p);
        Drop(range); Drop(context);
        result.store(0);
    }
    bool Create() {
        if(!host || host->Get<IUnityGraphics>()->GetRenderer()!=kUnityGfxRendererD3D11)return false;
        auto* bridge=host->Get<IUnityGraphicsD3D11>();
        auto* device=bridge?bridge->GetDevice():nullptr;
        if (!device) return false;
        D3D11_QUERY_DESC spec={D3D11_QUERY_TIMESTAMP_DISJOINT,0};
        if(FAILED(device->CreateQuery(&spec,&range)))return false;
        spec.Query=D3D11_QUERY_TIMESTAMP;
        for(auto& p:times) if(FAILED(device->CreateQuery(&spec,&p))){Reset();return false;}
        device->GetImmediateContext(&context);
        return context!=nullptr;
    }
    template<class T> bool Read(ID3D11Query* q,T* value) {
        // The caller fences the frame with a single texel ReadPixels *before*
        // requesting the result. Never spin, flush or block the render thread.
        return context->GetData(q,value,sizeof(T),D3D11_ASYNC_GETDATA_DONOTFLUSH)==S_OK;
    }
    void UNITY_INTERFACE_API Stamp(int id){
        if(id==0){
            result.store(0);
            if(!context&&!Create()){result.store(-1);return;}
            seen=0;
            context->Begin(range);
        }
        if(!context)return;
        if(id>=0&&id<count){
            context->End(times[id]);seen|=(1u<<id);
            if(id==count-1)context->End(range);
        }else if(id==count){
            D3D11_QUERY_DATA_TIMESTAMP_DISJOINT data{};
            if(!(seen&1u)||!(seen&(1u<<(count-1)))||!Read(range,&data)){result.store(-2);return;}
            if(data.Disjoint||!data.Frequency){result.store(-3);return;}
            UINT64 start=0;
            for(int i=0;i<count;i++){
                us[i]=-1;
                if(!(seen&(1u<<i)))continue;
                UINT64 tick;
                if(!Read(times[i],&tick)){result.store(-4);return;}
                if(!i)start=tick;
                if(tick<start){result.store(-5);return;}
                us[i]=double(tick-start)*1e6/double(data.Frequency);
            }
            result.store(1);
        }
    }
}
extern "C" {
    void UNITY_INTERFACE_EXPORT UNITY_INTERFACE_API UnityPluginLoad(IUnityInterfaces* u) {host=u;}
    void UNITY_INTERFACE_EXPORT UNITY_INTERFACE_API UnityPluginUnload(){Reset();host=nullptr;}
    UnityRenderingEvent UNITY_INTERFACE_EXPORT UNITY_INTERFACE_API CBStudyEvent(){return Stamp;}
    int UNITY_INTERFACE_EXPORT UNITY_INTERFACE_API CBStudyRead(double* dst,int size){
        int ready=result.load();
        if(ready!=1)return ready;
        if(!dst||size!=count)return -6;
        for(int i=0;i<count;i++)dst[i]=us[i];
        return 1;
    }
}

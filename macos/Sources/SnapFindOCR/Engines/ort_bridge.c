#include "ort_bridge.h"
#include "onnxruntime_c_api.h"

#include <dlfcn.h>
#include <libgen.h>
#include <limits.h>
#include <mach-o/dyld.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

typedef const OrtApiBase* (*OrtGetApiBaseFn)(void);

static void* g_ort_handle = NULL;
static OrtGetApiBaseFn g_ort_get_api_base = NULL;
static OrtEnv* g_ort_env = NULL;

static const OrtApi* load_ort_api(char* err_buf, size_t err_buf_len) {
    if (!g_ort_get_api_base) {
        char exe_path[PATH_MAX];
        uint32_t size = sizeof(exe_path);
        char first_err[512] = {0};
        // Primary: on-demand runtime downloaded inside the app to ~/Library/Application Support/SnapFind/runtime/
        const char* home = getenv("HOME");
        if (home && home[0]) {
            char support_path[PATH_MAX];
            snprintf(support_path, sizeof(support_path), "%s/Library/Application Support/SnapFind/runtime/libonnxruntime.dylib", home);
            g_ort_handle = dlopen(support_path, RTLD_LAZY | RTLD_LOCAL);
            if (!g_ort_handle) {
                const char* e0 = dlerror();
                if (e0) snprintf(first_err, sizeof(first_err), "%s", e0);
            }
        }
        // Fallback: legacy bundled Frameworks path
        if (!g_ort_handle && _NSGetExecutablePath(exe_path, &size) == 0) {
            char resolved[PATH_MAX];
            const char* base = realpath(exe_path, resolved) ? resolved : exe_path;
            char dir_buf[PATH_MAX];
            snprintf(dir_buf, sizeof(dir_buf), "%s", base);
            char* dir = dirname(dir_buf);
            char dylib_path[PATH_MAX];
            snprintf(dylib_path, sizeof(dylib_path), "%s/../Frameworks/libonnxruntime.dylib", dir);
            g_ort_handle = dlopen(dylib_path, RTLD_LAZY | RTLD_LOCAL);
            if (!g_ort_handle) {
                const char* e1 = dlerror();
                if (e1) snprintf(first_err, sizeof(first_err), "%s", e1);
            }
        }
        if (!g_ort_handle) {
            g_ort_handle = dlopen("@rpath/libonnxruntime.dylib", RTLD_LAZY | RTLD_LOCAL);
        }
        if (!g_ort_handle) {
            if (err_buf && err_buf_len) {
                const char* dl_err = dlerror();
                const char* msg = first_err[0] ? first_err : (dl_err ? dl_err : "not found");
                snprintf(err_buf, err_buf_len, "无法加载 libonnxruntime.dylib: %s", msg);
            }
            return NULL;
        }
        g_ort_get_api_base = (OrtGetApiBaseFn)dlsym(g_ort_handle, "OrtGetApiBase");
        if (!g_ort_get_api_base) {
            if (err_buf && err_buf_len) {
                snprintf(err_buf, err_buf_len, "libonnxruntime.dylib 缺少 OrtGetApiBase 符号");
            }
            return NULL;
        }
    }

    const OrtApiBase* base = g_ort_get_api_base();
    if (!base) {
        if (err_buf && err_buf_len) snprintf(err_buf, err_buf_len, "OrtGetApiBase returned NULL");
        return NULL;
    }
    const OrtApi* api = base->GetApi(ORT_API_VERSION);
    if (!api) {
        if (err_buf && err_buf_len) snprintf(err_buf, err_buf_len, "Incompatible ORT_API_VERSION");
        return NULL;
    }
    return api;
}

struct SnapOrtSession {
    const OrtApi* api;
    OrtSessionOptions* opts;
    OrtSession* session;
    OrtAllocator* allocator;
    char* input_name;
    char* output_name;
};

static void set_err(const OrtApi* api, OrtStatus* st, char* buf, size_t len) {
    if (!buf || len == 0) {
        if (st && api) api->ReleaseStatus(st);
        return;
    }
    if (st && api) {
        const char* msg = api->GetErrorMessage(st);
        snprintf(buf, len, "%s", msg ? msg : "unknown onnxruntime error");
        api->ReleaseStatus(st);
    } else {
        buf[0] = '\0';
    }
}

SnapOrtSession* snap_ort_create_session(const char* model_path, int threads, char* err_buf, size_t err_buf_len) {
    const OrtApi* api = load_ort_api(err_buf, err_buf_len);
    if (!api) return NULL;

    if (!g_ort_env) {
        OrtStatus* env_st = api->CreateEnv(ORT_LOGGING_LEVEL_ERROR, "SnapFindOCR", &g_ort_env);
        if (env_st) {
            set_err(api, env_st, err_buf, err_buf_len);
            g_ort_env = NULL;
            return NULL;
        }
    }

    SnapOrtSession* s = (SnapOrtSession*)calloc(1, sizeof(SnapOrtSession));
    if (!s) return NULL;
    s->api = api;

    OrtStatus* st = api->CreateSessionOptions(&s->opts);
    if (st) { set_err(api, st, err_buf, err_buf_len); snap_ort_release_session(s); return NULL; }

    if (threads > 0) {
        st = api->SetIntraOpNumThreads(s->opts, threads);
        if (st) api->ReleaseStatus(st);
        st = api->SetInterOpNumThreads(s->opts, 1);
        if (st) api->ReleaseStatus(st);
    }
    st = api->SetSessionGraphOptimizationLevel(s->opts, ORT_ENABLE_BASIC);
    if (st) api->ReleaseStatus(st);
    st = api->DisableCpuMemArena(s->opts);
    if (st) api->ReleaseStatus(st);
    st = api->DisableMemPattern(s->opts);
    if (st) api->ReleaseStatus(st);

    st = api->CreateSession(g_ort_env, model_path, s->opts, &s->session);
    if (st) { set_err(api, st, err_buf, err_buf_len); snap_ort_release_session(s); return NULL; }

    st = api->GetAllocatorWithDefaultOptions(&s->allocator);
    if (st) { set_err(api, st, err_buf, err_buf_len); snap_ort_release_session(s); return NULL; }

    st = api->SessionGetInputName(s->session, 0, s->allocator, &s->input_name);
    if (st) { set_err(api, st, err_buf, err_buf_len); snap_ort_release_session(s); return NULL; }

    st = api->SessionGetOutputName(s->session, 0, s->allocator, &s->output_name);
    if (st) { set_err(api, st, err_buf, err_buf_len); snap_ort_release_session(s); return NULL; }

    return s;
}

char* snap_ort_get_metadata(SnapOrtSession* s, const char* key) {
    if (!s || !s->session || !key) return NULL;
    OrtModelMetadata* meta = NULL;
    OrtStatus* st = s->api->SessionGetModelMetadata(s->session, &meta);
    if (st || !meta) {
        if (st) s->api->ReleaseStatus(st);
        return NULL;
    }
    char* val = NULL;
    st = s->api->ModelMetadataLookupCustomMetadataMap(meta, s->allocator, key, &val);
    s->api->ReleaseModelMetadata(meta);
    if (st || !val) {
        if (st) s->api->ReleaseStatus(st);
        return NULL;
    }
    char* copy = strdup(val);
    (void)s->api->AllocatorFree(s->allocator, val);
    return copy;
}

int snap_ort_run_float(
    SnapOrtSession* s,
    const float* input_data,
    const int64_t* input_dims,
    size_t input_rank,
    float** out_data,
    size_t* out_count,
    int64_t* out_dims,
    size_t* out_rank,
    char* err_buf,
    size_t err_buf_len
) {
    if (!s || !s->session || !input_data || !input_dims || !out_data || !out_count || !out_dims || !out_rank) {
        return -1;
    }
    *out_data = NULL;
    *out_count = 0;
    *out_rank = 0;

    size_t elem_count = 1;
    for (size_t i = 0; i < input_rank; i++) {
        elem_count *= (size_t)input_dims[i];
    }

    OrtMemoryInfo* mem_info = NULL;
    OrtStatus* st = s->api->CreateCpuMemoryInfo(OrtDeviceAllocator, OrtMemTypeDefault, &mem_info);
    if (st) { set_err(s->api, st, err_buf, err_buf_len); return -2; }

    OrtValue* input_tensor = NULL;
    st = s->api->CreateTensorWithDataAsOrtValue(
        mem_info,
        (void*)input_data,
        elem_count * sizeof(float),
        input_dims,
        input_rank,
        ONNX_TENSOR_ELEMENT_DATA_TYPE_FLOAT,
        &input_tensor
    );
    s->api->ReleaseMemoryInfo(mem_info);
    if (st) { set_err(s->api, st, err_buf, err_buf_len); return -3; }

    const char* input_names[1] = { s->input_name };
    const char* output_names[1] = { s->output_name };
    OrtValue* output_tensor = NULL;

    st = s->api->Run(s->session, NULL, input_names, (const OrtValue* const*)&input_tensor, 1, output_names, 1, &output_tensor);
    s->api->ReleaseValue(input_tensor);
    if (st || !output_tensor) {
        set_err(s->api, st, err_buf, err_buf_len);
        return -4;
    }

    OrtTensorTypeAndShapeInfo* shape_info = NULL;
    st = s->api->GetTensorTypeAndShape(output_tensor, &shape_info);
    if (st || !shape_info) {
        s->api->ReleaseValue(output_tensor);
        set_err(s->api, st, err_buf, err_buf_len);
        return -5;
    }

    size_t rank = 0;
    st = s->api->GetDimensionsCount(shape_info, &rank);
    if (st || rank == 0 || rank > 8) {
        s->api->ReleaseTensorTypeAndShapeInfo(shape_info);
        s->api->ReleaseValue(output_tensor);
        set_err(s->api, st, err_buf, err_buf_len);
        return -6;
    }
    st = s->api->GetDimensions(shape_info, out_dims, rank);
    size_t total_out = 0;
    if (!st) st = s->api->GetTensorShapeElementCount(shape_info, &total_out);
    s->api->ReleaseTensorTypeAndShapeInfo(shape_info);
    if (st) {
        s->api->ReleaseValue(output_tensor);
        set_err(s->api, st, err_buf, err_buf_len);
        return -7;
    }

    float* raw_out = NULL;
    st = s->api->GetTensorMutableData(output_tensor, (void**)&raw_out);
    if (st || !raw_out) {
        s->api->ReleaseValue(output_tensor);
        set_err(s->api, st, err_buf, err_buf_len);
        return -8;
    }

    float* copied = (float*)malloc(total_out * sizeof(float));
    if (!copied) {
        s->api->ReleaseValue(output_tensor);
        return -9;
    }
    memcpy(copied, raw_out, total_out * sizeof(float));
    s->api->ReleaseValue(output_tensor);

    *out_data = copied;
    *out_count = total_out;
    *out_rank = rank;
    return 0;
}

void snap_ort_free_floats(float* ptr) {
    if (ptr) free(ptr);
}

void snap_ort_free_string(char* ptr) {
    if (ptr) free(ptr);
}

void snap_ort_release_session(SnapOrtSession* s) {
    if (!s) return;
    if (s->api) {
        if (s->input_name && s->allocator) (void)s->api->AllocatorFree(s->allocator, s->input_name);
        if (s->output_name && s->allocator) (void)s->api->AllocatorFree(s->allocator, s->output_name);
        if (s->session) s->api->ReleaseSession(s->session);
        if (s->opts) s->api->ReleaseSessionOptions(s->opts);
    }
    free(s);
}


int snap_ort_verify(char* err_buf, size_t err_buf_len) {
    const OrtApi* api = load_ort_api(err_buf, err_buf_len);
    return api ? 0 : -1;
}

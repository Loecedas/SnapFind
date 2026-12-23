#ifndef SNAPFIND_ORT_BRIDGE_H
#define SNAPFIND_ORT_BRIDGE_H

#include <stddef.h>
#include <stdint.h>

#ifdef __cplusplus
extern "C" {
#endif

typedef struct SnapOrtSession SnapOrtSession;

/// Create a CPU Execution Provider ONNX Runtime session (intra_op_num_threads = threads, default 4).
/// Returns NULL on error and writes a human-readable message into err_buf (if non-NULL).
SnapOrtSession* snap_ort_create_session(const char* model_path, int threads, char* err_buf, size_t err_buf_len);

/// Read a custom metadata value (e.g. "character") from the ONNX model.
/// Returns a newly allocated UTF-8 string (free with snap_ort_free_string) or NULL if absent.
char* snap_ort_get_metadata(SnapOrtSession* session, const char* key);

/// Run a single Float32 NCHW input tensor and copy the first Float32 output tensor into *out_data.
/// Caller must free *out_data with snap_ort_free_floats.
/// out_dims must hold at least 8 int64_t entries; *out_rank receives the output tensor rank.
/// Returns 0 on success, non-zero on error.
int snap_ort_run_float(
    SnapOrtSession* session,
    const float* input_data,
    const int64_t* input_dims,
    size_t input_rank,
    float** out_data,
    size_t* out_count,
    int64_t* out_dims,
    size_t* out_rank,
    char* err_buf,
    size_t err_buf_len
);

void snap_ort_free_floats(float* ptr);
void snap_ort_free_string(char* ptr);
void snap_ort_release_session(SnapOrtSession* session);

/// Verify libonnxruntime.dylib can be loaded and exports OrtGetApiBase (returns 0 on success).
int snap_ort_verify(char* err_buf, size_t err_buf_len);

#ifdef __cplusplus
}
#endif

#endif

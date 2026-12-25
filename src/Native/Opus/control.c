#include <opus.h>

/* The Apple ARM64 variadic ABI differs from a fixed three-argument call.
   Leave the native compiler in charge of the varargs for integer controls. */
int ars_opus_encoder_ctl(OpusEncoder *encoder, int request, int value)
{
    return opus_encoder_ctl(encoder, request, value);
}

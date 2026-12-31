#pragma once
#include <stdint.h>

// Request bytes are borrowed for the call. Free every non-null reply exactly once.
typedef uint8_t *(*SindriInvoke)(const uint8_t *request, int32_t length, int32_t *replyLength);
typedef void (*SindriFree)(uint8_t *reply);
void sindri_intents_register(SindriInvoke invoke, SindriFree release);

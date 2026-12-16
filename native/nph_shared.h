/*
 * ETS2/ATS NowPlayingHUD - shared memory protocol between the tray app (producer)
 * and the in-game plugin (consumer). Keep in sync with app/ETS2-ATS-NowPlayingHUD/SharedChannel.cs.
 *
 * One named file mapping:  "Local\\ETS2-ATS-NowPlayingHUD.frame"
 *   [0 .. 64)                      NphHeader
 *   [64 .. 64 + NPH_BUF_BYTES)     pixel buffer 0
 *   [64 + NPH_BUF_BYTES .. )       pixel buffer 1
 * The producer writes the back buffer, then publishes it by setting
 * frontIndex and incrementing frameId.
 */
#ifndef NPH_SHARED_H
#define NPH_SHARED_H
#include <stdint.h>

#define NPH_MAPPING_NAME L"Local\\ETS2-ATS-NowPlayingHUD.frame"
#define NPH_MAGIC        0x3148504Eu /* 'NPH1' */
#define NPH_VERSION      1u
#define NPH_MAX_CHANNELS 1           /* one widget; the code keeps the per-channel structure */
#define NPH_MAX_W        2048
#define NPH_MAX_H        1024
#define NPH_BUF_BYTES    ((uint32_t)NPH_MAX_W * NPH_MAX_H * 4u)
#define NPH_HEADER_BYTES 64u
#define NPH_MAP_BYTES    (NPH_HEADER_BYTES + 2u * NPH_BUF_BYTES)

/* texFormat */
#define NPH_FMT_BGRA 0u
#define NPH_FMT_RGBA 1u

typedef struct NphHeader {
    uint32_t magic;          /* NPH_MAGIC */
    uint32_t version;        /* NPH_VERSION */
    /* consumer (game) -> producer */
    uint32_t texWidth;       /* size of the in-game marker texture, 0 = unknown */
    uint32_t texHeight;
    uint32_t texFormat;      /* NPH_FMT_* byte order the game wants */
    uint32_t consumerTick;   /* GetTickCount() when the widget was last drawn */
    /* producer -> consumer */
    uint32_t producerTick;   /* GetTickCount() heartbeat of the tray app */
    uint32_t frontIndex;     /* 0 or 1: buffer holding the latest frame */
    uint32_t frameWidth;
    uint32_t frameHeight;
    uint32_t frameStride;    /* bytes per row */
    uint32_t consumerFlags;  /* NPH_TAGF_* of the in-game texture */
    volatile int64_t frameId;/* incremented after each published frame */
    uint8_t  reserved[8];
} NphHeader;

/* Marker embedded in the first 16 bytes (first 4 pixels, row 0) of the
 * placeholder texture shipped in the game-side mod:
 *   'N','P','H','U','D','T','X','1', 0, NPH_VERSION, flags, 0, 0, 0, 0, 0
 * (stored in BGRA byte order inside the .dds) */
#define NPH_MARKER_TAG "NPHUDTX1"

/* tag flags */
#define NPH_TAGF_FLIPV 1u  /* the texture is sampled upside down: producer flips */

#endif

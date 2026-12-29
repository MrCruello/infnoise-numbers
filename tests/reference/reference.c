/* Prints reference values from the upstream C code (healthcheck.c, KeccakF-1600-reference.c).
   Build with the upstream sources and a stub ftdi.h that defines `struct ftdi_context { int x; };`
   The output is stored as upstream.txt and compared with the C# port by the tests. */
#include <stdio.h>
#include <string.h>
#include "libinfnoise_private.h"
#include "KeccakF-1600-interface.h"

static uint64_t seed = 12345;
static double noise(void) {
    seed = seed * 6364136223846793005ull + 1442695040888963407ull;
    return (double)(seed >> 40) / 16777216.0 - 0.5;
}

int main(void) {
    unsigned char st[200], data[64], out[136];
    KeccakInitialize(); KeccakInitializeState(st);
    for (int r = 0; r < 5; r++) {
        for (int i = 0; i < 64; i++) data[i] = (unsigned char)(r * 71 + i * 13);
        KeccakAbsorb(st, data, 8);
        KeccakExtract(st, out, 17);
        printf("K ");
        for (int i = 0; i < 136; i++) printf("%02x", out[i]);
        printf("\n");
    }
    struct infnoise_health_state hc;
    memset(&hc, 0, sizeof hc);
    inmHealthCheckStart(&hc, PREDICTION_BITS, DESIGN_K, false);
    double a = 0.3; bool even = false, odd = false; int fails = 0;
    for (int block = 1; block <= 6000; block++) {
        inmClearEntropyLevel(&hc);
        for (int i = 0; i < 512; i++) {
            a += noise() / 1024; if (a > 1) a = 1; if (a < 0) a = 0;
            bool bit = a > 0.5;
            a = bit ? 1.84 * a - 0.84 : 1.84 * a;
            /* a stuck stretch, to exercise the run-length failure */
            if (block == 5000 && i < 100) bit = true;
            if (i & 1) even = bit; else odd = bit;
            if (!inmHealthCheckAddBit(&hc, even, odd, i & 1)) fails++;
        }
        if (block % 50 == 0 || block == 157)
            printf("H %d %u %u %u %d %d %d\n", block, inmGetEntropyLevel(&hc), hc.numBitsOfEntropy, hc.numBitsSampled,
                inmHealthCheckOkToUseData(&hc), inmEntropyOnTarget(&hc, inmGetEntropyLevel(&hc), 512), fails);
    }
    return 0;
}

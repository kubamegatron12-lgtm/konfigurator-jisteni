/*
 * Přehraje požadavky JSON (jeden na řádek) přes nativní knihovnu kjcore a odpovědi zapíše
 * po řádcích. Výstup se v CI porovnává s řízenou implementací (tests/Kj.Replay) – musí být
 * bajtově shodný. Použití: replay <požadavky.jsonl> <odpovědi.jsonl> <úložiště.json>
 */
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include "kjcore.h"

int main(int argc, char** argv)
{
    if (argc < 4) { fprintf(stderr, "použití: replay <požadavky.jsonl> <odpovědi.jsonl> <úložiště.json>\n"); return 2; }
    FILE* in = fopen(argv[1], "rb");
    FILE* out = fopen(argv[2], "wb");
    if (!in || !out) { fprintf(stderr, "nelze otevřít soubory\n"); return 1; }
    kj_handle h = kj_open(argv[3]);
    if (!h) { fprintf(stderr, "kj_open: %s\n", kj_last_error()); return 1; }
    size_t cap = 1 << 20, n = 0; char* buf = (char*)malloc(cap); int c, count = 0;
    if (!buf) return 1;
    for (;;) {
        c = fgetc(in);
        if (c == EOF || c == '\n') {
            while (n && buf[n - 1] == '\r') n--;
            buf[n] = 0;
            if (n) { char* r = kj_call(h, buf); fputs(r, out); fputc('\n', out); kj_free(r); count++; }
            n = 0;
            if (c == EOF) break;
            continue;
        }
        if (n + 2 > cap) { cap *= 2; char* nb = (char*)realloc(buf, cap); if (!nb) return 1; buf = nb; }
        buf[n++] = (char)c;
    }
    fclose(in); fclose(out); free(buf); kj_close(h);
    printf("přehráno požadavků: %d\n", count);
    return 0;
}

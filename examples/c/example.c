/*
 * Ukázka použití knihovny kjcore z jazyka C (Konfigurátor jištění 2.2.0).
 *
 * Windows (Developer Command Prompt for VS, x64):
 *   cl /nologo /W4 /utf-8 /I..\..\include example.c kjcore.lib
 *   (kjcore.dll musí ležet vedle example.exe nebo v PATH)
 * Linux:
 *   gcc -std=c99 -Wall -I../../include example.c -L. -lkjcore -Wl,-rpath,'$ORIGIN' -o example
 *
 * Postup: nový projekt -> spotřebič (zásuvkový okruh) -> změna vlastnosti -> vyhodnocení
 * -> výkres -> vyhledání artiklu v datovém portálu -> přiřazení artiklu -> kusovník CSV.
 */
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <stdarg.h>
#ifdef _WIN32
#  include <windows.h>
#endif
#include "kjcore.h"

/* sestaví řetězec podle formátu do nové paměti (malloc) */
static char* fmt(const char* f, ...)
{
    va_list a, b;
    va_start(a, f); va_copy(b, a);
    int n = vsnprintf(NULL, 0, f, a);
    va_end(a);
    char* s = (char*)malloc((size_t)n + 1);
    if (s) vsnprintf(s, (size_t)n + 1, f, b);
    va_end(b);
    return s;
}

/* zavolá příkaz; při chybě vypíše hlášení a vrátí NULL, jinak celou odpověď (uvolnit kj_free) */
static char* run(kj_handle h, const char* cmd, const char* params)
{
    char* resp = kj_cmd(h, cmd, params);
    char* ok = kj_json_get_string(resp, "ok");
    int good = ok && strcmp(ok, "true") == 0;
    kj_free(ok);
    if (!good) {
        char* err = kj_json_get_string(resp, "error");
        fprintf(stderr, "chyba v příkazu %s: %s\n", cmd, err ? err : "?");
        kj_free(err); kj_free(resp);
        return NULL;
    }
    return resp;
}

/* nahradí projekt *prj hodnotou result.project z odpovědi */
static int take_project(char** prj, char* resp)
{
    if (!resp) return 0;
    char* p = kj_json_get(resp, "result.project");
    kj_free(resp);
    if (!p) return 0;
    kj_free(*prj); *prj = p;
    return 1;
}

int main(int argc, char** argv)
{
#ifdef _WIN32
    SetConsoleOutputCP(CP_UTF8);   /* výpis českých znaků v konzoli */
#endif
    if (kj_abi() != KJ_ABI) { fprintf(stderr, "nesouhlasí ABI knihovny\n"); return 1; }
    printf("kjcore %s, ABI %d\n", kj_version(), kj_abi());

    /* vlastní úložiště hostitelské aplikace (ceny, správa artiklů) */
    const char* store = argc > 1 ? argv[1] : "kj-ukazka-db-user.json";
    kj_handle h = kj_open(store);
    if (!h) { fprintf(stderr, "kj_open: %s\n", kj_last_error()); return 1; }

    int rc = 1;
    char *prj = NULL, *r = NULL, *id = NULL, *key = NULL, *params = NULL;

    /* 1) nový projekt */
    r = run(h, "project_new", "{\"settings\":{\"name\":\"RD Novák\",\"code\":\"+RH\",\"earth\":\"TN-C-S\",\"supply\":\"3f400NPE\"}}");
    if (!r) goto done;
    prj = kj_json_get(r, "result"); kj_free(r);

    /* 2) spotřebič: zásuvkový okruh */
    params = fmt("{\"project\":%s,\"kind\":\"ac\",\"type\":\"socket\",\"name\":\"Zásuvky kuchyň\"}", prj);
    r = run(h, "item_new", params); free(params);
    if (!r) goto done;
    id = kj_json_get_string(r, "result.item_id");
    if (!take_project(&prj, r)) goto done;
    printf("spotřebič přidán, id %s\n", id);

    /* 3) vlastnost: délka kabelu 40 m (navazující úpravy stejně jako v dialogu vlastností) */
    params = fmt("{\"project\":%s,\"item_id\":\"%s\",\"key\":\"length\",\"value\":40}", prj, id);
    r = run(h, "item_set", params); free(params);
    if (!take_project(&prj, r)) goto done;

    /* 4) vyhodnocení */
    params = fmt("{\"project\":%s}", prj);
    r = run(h, "evaluate", params); free(params);
    if (!r) goto done;
    {
        char* prot = kj_json_get_string(r, "result.items.0.protection");
        char* cab  = kj_json_get_string(r, "result.items.0.cable");
        char* pass = kj_json_get_string(r, "result.items.0.pass");
        int nmsg = kj_json_count(r, "result.items.0.messages");
        int nbom = kj_json_count(r, "result.bom.rows");
        printf("jištění: %s, kabel: %s, vyhovuje: %s, hlášení: %d, řádků kusovníku: %d\n",
               prot ? prot : "?", cab ? cab : "?", pass ? pass : "?", nmsg, nbom);
        for (int i = 0; i < nmsg; i++) {
            char path[64]; snprintf(path, sizeof path, "result.items.0.messages.%d.text", i);
            char* t = kj_json_get_string(r, path);
            if (t) printf("  - %s\n", t);
            kj_free(t);
        }
        kj_free(prot); kj_free(cab); kj_free(pass); kj_free(r);
    }

    /* 5) výkres: primitiva (čáry, texty, oblouky…) pro vykreslení v hostitelské aplikaci */
    params = fmt("{\"project\":%s,\"page\":\"AC\"}", prj);
    r = run(h, "schematic", params); free(params);
    if (!r) goto done;
    {
        double w = 0, hgt = 0;
        kj_json_get_number(r, "result.w", &w); kj_json_get_number(r, "result.h", &hgt);
        printf("výkres AC: %.0f x %.0f, primitiv: %d, aktivních oblastí: %d\n",
               w, hgt, kj_json_count(r, "result.prims"), kj_json_count(r, "result.hits"));
        kj_free(r);
    }

    /* 6) datový portál: vyhledání a přiřazení konkrétního artiklu */
    r = run(h, "portal_search", "{\"query\":\"LTE-16B-1\",\"limit\":5}");
    if (!r) goto done;
    key = kj_json_get_string(r, "result.entries.0.key");
    {
        char* art = kj_json_get_string(r, "result.entries.0.article_no");
        char* desc = kj_json_get_string(r, "result.entries.0.description");
        printf("portál: %s  %s\n", art ? art : "?", desc ? desc : "");
        kj_free(art); kj_free(desc); kj_free(r);
    }
    if (!key) goto done;
    params = fmt("{\"project\":%s,\"item_id\":\"%s\",\"key\":\"%s\"}", prj, id, key);
    r = run(h, "portal_assign", params); free(params);
    if (!take_project(&prj, r)) goto done;
    printf("přiřazen artikl %s\n", key);

    /* 7) kusovník CSV (UTF-8 s BOM, středník) */
    params = fmt("{\"project\":%s}", prj);
    r = run(h, "bom_csv", params); free(params);
    if (!r) goto done;
    {
        char* csv = kj_json_get_string(r, "result.csv");
        FILE* f = csv ? fopen("kusovnik.csv", "wb") : NULL;
        if (f) { fputs(csv, f); fclose(f); printf("kusovník uložen do kusovnik.csv (%zu B)\n", strlen(csv)); }
        kj_free(csv); kj_free(r);
    }

    /* 8) chybový požadavek: knihovna vrací obálku s chybou, nic nespadne */
    r = kj_call(h, "{\"cmd\":\"neexistuje\"}");
    { char* e = kj_json_get_string(r, "error"); printf("ukázka chyby: %s\n", e ? e : "?"); kj_free(e); }
    kj_free(r);

    /* projekt lze uložit jako soubor .kjp: {"prj": <prj>} */
    {
        FILE* f = fopen("ukazka.kjp", "wb");
        if (f) { fprintf(f, "{\"app\":\"konfigurator-jisteni\",\"prj\":%s}", prj); fclose(f); }
    }
    printf("hotovo\n");
    rc = 0;

done:
    kj_free(prj); kj_free(id); kj_free(key);
    kj_close(h);
    return rc;
}

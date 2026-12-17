/*
 * Kouřový test nativní knihovny kjcore: okrajové vstupy, chyby, opakovaná volání a více vláken.
 * Použití: smoke <soubor.kjp> [výstup.json]  – vyhodnotí projekt a odpověď zapíše do souboru
 * (porovnání s řízenou implementací v CI). Návratový kód 0 = vše prošlo.
 */
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include "kjcore.h"
#ifdef _WIN32
#  include <windows.h>
typedef HANDLE thr_t;
#  define THREAD_FN DWORD WINAPI
#  define THREAD_RET return 0
static int thr_start(thr_t* t, LPTHREAD_START_ROUTINE f, void* a) { *t = CreateThread(NULL, 0, f, a, 0, NULL); return *t != NULL; }
static void thr_join(thr_t t) { WaitForSingleObject(t, INFINITE); CloseHandle(t); }
#else
#  include <pthread.h>
typedef pthread_t thr_t;
#  define THREAD_FN void*
#  define THREAD_RET return NULL
static int thr_start(thr_t* t, void* (*f)(void*), void* a) { return pthread_create(t, NULL, f, a) == 0; }
static void thr_join(thr_t t) { pthread_join(t, NULL); }
#endif

static int fails = 0;
#define CHECK(c, msg) do { if (!(c)) { fprintf(stderr, "SELHALO: %s (%s:%d)\n", msg, __FILE__, __LINE__); fails++; } else printf("ok   %s\n", msg); } while (0)

static int is_ok(const char* resp) { char* v = kj_json_get_string(resp, "ok"); int r = v && !strcmp(v, "true"); kj_free(v); return r; }

static char* read_file(const char* path)
{
    FILE* f = fopen(path, "rb"); if (!f) return NULL;
    fseek(f, 0, SEEK_END); long n = ftell(f); fseek(f, 0, SEEK_SET);
    char* s = (char*)malloc((size_t)n + 1); if (!s) { fclose(f); return NULL; }
    size_t k = fread(s, 1, (size_t)n, f); s[k] = 0; fclose(f); return s;
}

static kj_handle shared;
static char* req_eval;
static volatile int thread_fails = 0;

static THREAD_FN worker(void* arg)
{
    (void)arg;
    for (int i = 0; i < 20; i++) {
        char* r = kj_call(shared, req_eval);
        if (!is_ok(r)) thread_fails++;
        kj_free(r);
    }
    THREAD_RET;
}

int main(int argc, char** argv)
{
    if (argc < 2) { fprintf(stderr, "použití: smoke <soubor.kjp> [výstup.json]\n"); return 2; }
    printf("kjcore %s ABI %d\n", kj_version(), kj_abi());
    CHECK(kj_abi() == KJ_ABI, "ABI odpovídá hlavičce");

    /* neplatné vstupy */
    char* r = kj_call(0, "{\"cmd\":\"version\"}");
    CHECK(r && !is_ok(r), "neplatný handle -> chyba v obálce"); kj_free(r);
    kj_handle h = kj_open("kj-smoke-db-user.json");
    CHECK(h != 0, "kj_open");
    r = kj_call(h, NULL);              CHECK(r && !is_ok(r), "NULL požadavek -> chyba"); kj_free(r);
    r = kj_call(h, "toto není JSON");  CHECK(r && !is_ok(r), "neplatný JSON -> chyba"); kj_free(r);
    r = kj_cmd(h, NULL, NULL);         CHECK(r && !is_ok(r), "chybějící cmd -> chyba"); kj_free(r);
    r = kj_cmd(h, "version", "[1,2]"); CHECK(r && !is_ok(r), "parametry nejsou objekt -> chyba"); kj_free(r);
    r = kj_cmd(h, "version", NULL);    CHECK(is_ok(r), "version bez parametrů"); kj_free(r);
    kj_free(NULL);
    CHECK(kj_json_get(NULL, "a") == NULL, "kj_json_get(NULL) -> NULL");
    CHECK(kj_json_get("{\"a\":[1,{\"b\":\"č\"}]}", "a.5") == NULL, "index mimo rozsah -> NULL");
    { char* s = kj_json_get_string("{\"a\":[1,{\"b\":\"č\"}]}", "a.1.b"); CHECK(s && !strcmp(s, "č"), "UTF-8 řetězec přes cestu"); kj_free(s); }
    { double d = 0; CHECK(kj_json_get_number("{\"x\":2.5}", "x", &d) == 1 && d == 2.5, "kj_json_get_number"); }
    CHECK(kj_json_count("{\"a\":[1,2,3]}", "a") == 3, "kj_json_count");

    /* vyhodnocení projektu */
    char* kjp = read_file(argv[1]);
    CHECK(kjp != NULL, "načtení projektu .kjp");
    if (!kjp) return 1;
    size_t n = strlen(kjp) + 64;
    req_eval = (char*)malloc(n);
    snprintf(req_eval, n, "{\"cmd\":\"evaluate\",\"project\":%s}", kjp);
    r = kj_call(h, req_eval);
    CHECK(is_ok(r), "evaluate");
    int items = kj_json_count(r, "result.items");
    printf("     spotřebičů: %d, řádků kusovníku: %d\n", items, kj_json_count(r, "result.bom.rows"));
    CHECK(items > 0, "výsledek obsahuje spotřebiče");
    if (argc > 2) { FILE* f = fopen(argv[2], "wb"); if (f) { fputs(r, f); fclose(f); } }
    kj_free(r);

    /* opakovaná volání (únik paměti by se projevil růstem; zde jen funkčnost) */
    int okc = 0;
    for (int i = 0; i < 200; i++) { r = kj_call(h, req_eval); okc += is_ok(r); kj_free(r); }
    CHECK(okc == 200, "200 opakovaných vyhodnocení");

    /* více vláken nad jednou instancí + druhá instance */
    shared = h;
    thr_t t[4]; int started = 0;
    for (int i = 0; i < 4; i++) started += thr_start(&t[i], worker, NULL);
    for (int i = 0; i < started; i++) thr_join(t[i]);
    CHECK(started == 4 && thread_fails == 0, "4 vlákna x 20 volání nad jednou instancí");
    kj_handle h2 = kj_open("kj-smoke-db-user-2.json");
    r = kj_call(h2, req_eval); CHECK(h2 && is_ok(r), "druhá instance"); kj_free(r);
    kj_close(h2);

    kj_close(h);
    r = kj_call(h, "{\"cmd\":\"version\"}"); CHECK(r && !is_ok(r), "volání po kj_close -> chyba"); kj_free(r);
    kj_close(h);  /* dvojí zavření se ignoruje */

    free(req_eval); free(kjp);
    printf(fails ? "VÝSLEDEK: %d chyb\n" : "VÝSLEDEK: vše prošlo\n", fails);
    return fails ? 1 : 0;
}

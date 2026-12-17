/*
 * kjcore.h – rozhraní C nativní knihovny jádra Konfigurátoru jištění (verze 2.2.0, ABI 1)
 *
 * Knihovna: Windows x64  kjcore.dll  (import knihovna kjcore.lib)
 *           Linux x64    libkjcore.so (sestavení pro vývoj a testy)
 * Knihovna je sestavená technologií .NET NativeAOT: obsahuje strojový kód, nevyžaduje
 * instalovaný .NET runtime a vestavěnou databázi přístrojů, kabelů a symbolů.
 *
 * Princip: jedna obecná funkce kj_call() přijímá požadavek JSON {"cmd":"…", …parametry}
 * a vrací odpověď JSON {"ok":true,"result":…} nebo {"ok":false,"error":"…"}.
 * Seznam příkazů a schémata parametrů a výsledků: docs/C-API.md.
 *
 * Pravidla:
 *  - Všechny řetězce jsou UTF-8 ukončené nulou (i české znaky v názvech a hlášeních).
 *  - Řetězce vrácené z kj_call, kj_cmd a kj_json_get* alokuje knihovna; uvolňují se
 *    VÝHRADNĚ funkcí kj_free() (ne free() z CRT volající aplikace).
 *  - Řetězce z kj_version() a kj_last_error() se neuvolňují.
 *  - Žádná funkce nevyhazuje výjimku ani neukončuje proces kvůli chybě vstupu.
 *  - Volání téže instance (handle) z více vláken jsou serializována zámkem; pro paralelní
 *    výpočty lze otevřít více instancí. Úložiště (soubor) by ale neměly sdílet dvě instance
 *    zapisující současně.
 *  - Projekt je bezstavový z pohledu knihovny: volající předá projekt JSON (formát .kjp,
 *    objekt "prj" nebo celý soubor) a příkazy, které ho mění, vrací upravený projekt.
 *  - Konvence volání: cdecl (na x64 Windows jediná konvence, KJ_CALL je jen pro úplnost).
 */
#ifndef KJCORE_H
#define KJCORE_H

#include <stdint.h>

#if defined(_WIN32)
#  define KJ_CALL __cdecl
#  if defined(KJCORE_NO_DLLIMPORT) /* např. při načítání přes LoadLibrary/GetProcAddress */
#    define KJ_API
#  else
#    define KJ_API __declspec(dllimport)
#  endif
#else
#  define KJ_CALL
#  define KJ_API
#endif

#ifdef __cplusplus
extern "C" {
#endif

/** Neprůhledný identifikátor instance jádra; 0 = neplatná instance. */
typedef intptr_t kj_handle;

/** Verze ABI tohoto rozhraní (1). Při nesouladu s KJ_ABI nepoužívat. */
#define KJ_ABI 1
KJ_API int KJ_CALL kj_abi(void);

/** Verze knihovny, např. "2.2.0". Statický řetězec – neuvolňovat. */
KJ_API const char* KJ_CALL kj_version(void);

/**
 * Otevře instanci jádra.
 * store_path: cesta k souboru úložiště uživatele (ceny, správa artiklů, online katalog),
 *             např. "%APPDATA%\\ElektroCAD\\kj-db-user.json". NULL nebo "" = výchozí
 *             úložiště konfigurátoru (%APPDATA%\\Konfigurátor jištění\\db-user.json).
 *             Neexistující soubor se vytvoří při prvním uložení.
 * Vrací handle, nebo 0 při chybě (text chyby: kj_last_error()).
 */
KJ_API kj_handle KJ_CALL kj_open(const char* store_path);

/** Text poslední chyby kj_open() v aktuálním vlákně, nebo NULL. Neuvolňovat. */
KJ_API const char* KJ_CALL kj_last_error(void);

/** Zavře instanci. Neplatný handle se ignoruje. */
KJ_API void KJ_CALL kj_close(kj_handle h);

/**
 * Provede požadavek JSON, např. {"cmd":"evaluate","project":{…}}.
 * Vrací vždy nenulový řetězec s odpovědí JSON – uvolnit kj_free().
 */
KJ_API char* KJ_CALL kj_call(kj_handle h, const char* request_json);

/**
 * Totéž co kj_call(), příkaz a parametry odděleně:
 * kj_cmd(h, "portal_search", "{\"query\":\"LTE-16B\"}"). params_json může být NULL.
 * Vrací vždy nenulový řetězec s odpovědí JSON – uvolnit kj_free().
 */
KJ_API char* KJ_CALL kj_cmd(kj_handle h, const char* cmd, const char* params_json);

/** Uvolní řetězec vrácený knihovnou. NULL se ignoruje. */
KJ_API void KJ_CALL kj_free(char* s);

/* ---- pomocné funkce pro čtení odpovědí bez vlastní knihovny JSON ----
 * Cesta je tečková, indexy polí čísly: "result.items.0.protection", "result.project".
 * Pro větší objem dat se doporučuje vlastní parser JSON (např. cJSON, yyjson).        */

/** Hodnota na cestě jako text JSON (objekt, pole, "řetězec" s uvozovkami…), nebo NULL. Uvolnit kj_free(). */
KJ_API char* KJ_CALL kj_json_get(const char* json, const char* path);

/** Hodnota na cestě jako prostý text (řetězec bez uvozovek, číslo, true/false), nebo NULL. Uvolnit kj_free(). */
KJ_API char* KJ_CALL kj_json_get_string(const char* json, const char* path);

/** Číslo na cestě do *out. Vrací 1 při úspěchu, 0 pokud hodnota chybí nebo není číslo. */
KJ_API int KJ_CALL kj_json_get_number(const char* json, const char* path, double* out);

/** Počet prvků pole nebo vlastností objektu na cestě; -1, pokud hodnota chybí nebo je skalár. */
KJ_API int KJ_CALL kj_json_count(const char* json, const char* path);

#ifdef __cplusplus
}
#endif

#endif /* KJCORE_H */

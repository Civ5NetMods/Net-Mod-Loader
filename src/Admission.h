#pragma once
// Shared x86 ABI. The service and its status function belong to the loader.
// A plugin never owns the address registered with an event source.
enum { C5ML_ADMISSION_ABI=1, C5ML_NETWORK_READY=6 };
// Every current listener gets the event. Only an explicit refusal counts.
enum { C5ML_CONTINUE=0, C5ML_REFUSE=1 };
typedef struct {
    unsigned size;
    void *context;
    int (__cdecl *isHost)(void *);
    int (__cdecl *getVerifiedSteamID)(void *,unsigned *,unsigned *);
} C5MLJoin;
typedef struct {
    unsigned size,abi;
    unsigned (__cdecl *status)(unsigned *seen,unsigned *resolved,unsigned *denied);
    // Single writer on the UI thread. IDs must outlive plugin reloads.
    unsigned (__cdecl *nextRoom)(void);
} C5MLAdmissionService;
typedef struct {
    unsigned size,abi;
    // Zero until publication. Change on each room, even for the same host.
    unsigned (__cdecl *room)(void);
    int (__cdecl *decide)(const C5MLJoin *);
    // UI owner only, when the parent abandons an unfinished lobby.
    void (__cdecl *endRoom)(void);
} C5MLAdmissionClient;
typedef const C5MLAdmissionClient *(__cdecl *C5MLBindAdmissionFn)(const C5MLAdmissionService *);

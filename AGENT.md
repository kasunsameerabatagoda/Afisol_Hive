# AFISOL Hive — Agent Architecture & Coding Standards (`AGENT.md`)

All agents (`ui-design-planner`, `coding-agent`, `security-reviewer`, and parent coordinators) MUST read and enforce the rules in this file before designing, implementing, or reviewing any feature in **AFISOL Hive** (`d:\AFISOL_HIVEP\AfisolHiveP`).

---

## 1. Mandatory Layered Coding Pattern

Every feature MUST follow this strict one-way call chain — **no layer may skip an adjacent layer**:

```text
Frontend (React/TS)  ──►  Controller (HiveP.Api)  ──►  BLL (HiveP.BLL)  ──►  DAL (HiveP.DAL)  ──►  PostgreSQL Stored Procedures / Functions
```

### Layer Responsibilities & Boundaries

| Layer | Project / Path | Allowed Responsibilities | Strictly Forbidden |
|---|---|---|---|
| **1. Frontend** | `AfisolHiveP/frontend/src/` | Render UI (`#19356b` AFISOL Hive theme), manage view state, call REST Controllers via `apiFetch` (`frontend/src/api/client.ts`), subscribe to SignalR `/hubs/chat` | Direct database access, trusting client-side role checks as security controls, `dangerouslySetInnerHTML` |
| **2. Controller** | `AfisolHiveP/src/HiveP.Api/Controllers/` | HTTP routing (`/api/v2/...`), authentication & `RequireAdmin` checks, request DTO binding, calling **BLL services only**, broadcasting SignalR events, returning `IActionResult` | Calling `DAL` repositories directly, injecting `HivePDbContext` or `NpgsqlConnection`, writing business rules or SQL |
| **3. BLL (Business Logic Layer)** | `AfisolHiveP/src/HiveP.BLL/Services/` | Domain & security rules (e.g., `PermissionBllService`, `ScopeEnforcer`, strict-mode department validation, last-admin protection, `User ∩ Agent` least-privilege intersection), orchestrating **DAL repositories** | Touching `HttpContext`, `IActionResult`, `NpgsqlConnection`, `HivePDbContext`, or writing SQL |
| **4. DAL (Data Access Layer)** | `AfisolHiveP/src/HiveP.DAL/Repositories/` | Opening `NpgsqlConnection` and executing **PostgreSQL Stored Procedures (`CALL sp_*`) and Functions (`SELECT * FROM fn_*`)** with parameterized `NpgsqlCommand` (`Parameters.AddWithValue` / `NpgsqlParameter`), mapping `NpgsqlDataReader` to Domain/DTO models (see `StoredProcRepository.cs`) | Inline ad-hoc table `SELECT` / `INSERT` / `UPDATE` / `DELETE` statements in C#, string-concatenated SQL, or business/HTTP logic |
| **5. Database (Stored Procedures)** | PostgreSQL (`afisol_hivep`) | `CREATE OR REPLACE PROCEDURE public.sp_*` for mutations (`INSERT`/`UPDATE`/`DELETE`) and `CREATE OR REPLACE FUNCTION public.fn_*` for queries & atomic check-and-audit operations | Unquoted PascalCase column identifiers (always quote EF-created PascalCase columns such as `"Id"`, `"Name"`, `"TargetType"` to prevent SQL state `42703`), dynamic string-concatenated SQL without `format(%I/%L)` |

---

## 2. Multi-Agent Delivery Workflow & Gates

1. **Stage A — UI Design First (`ui-design-planner`):**
   - Before any code is modified in `src/` or `frontend/`, `ui-design-planner` produces a visual, interactive HTML prototype in the artifact directory.
2. **User UI Approval Gate (Hard Stop):**
   - **Zero application coding starts** until the user explicitly approves the designed UI. Requested UI adjustments iterate in Stage A.
3. **Implementation (`coding-agent`):**
   - After User UI Approval, `coding-agent` implements the database stored procedures, DAL repository, BLL service, API controller, and React UI strictly following Section 1 (`Frontend → Controller → BLL → DAL → Stored Procedures`), verifying `dotnet build` and `npm run build` with 0 errors.
4. **Independent Security Review (`security-reviewer`):**
   - Reviews each phase and executes a full-project security + architectural compliance audit after development.
   - Verifies OWASP Top 10, LLM prompt-injection & tool-agency controls, complete mediation (`IScopeEnforcer` + `RequireAdmin`), zero hardcoded secrets, and **zero layer-bypass violations** (no Controller → DAL/DbContext shortcuts, no ad-hoc SQL outside stored procedures).
   - Deployment (e.g., to `192.168.0.40`) is blocked until `security-reviewer` issues a **PASS** (zero open Critical/High findings).

---

## 3. PostgreSQL Stored Procedure Conventions (`afisol_hivep`)

- **Naming:**
  - Write/mutation procedures: `public.sp_<domain>_<action>` (called from DAL via `CALL sp_<domain>_<action>(@p_...)`).
  - Read/query or atomic check functions: `public.fn_<domain>_<action>` (called from DAL via `SELECT ... FROM fn_<domain>_<action>(@p_...)`).
- **Parameter Prefix:** Prefix all SQL parameters with `p_` (e.g., `p_target_type`, `p_target_id`) to avoid ambiguity with table column names.
- **Identifier Quoting:** Tables in `afisol_hivep` use lowercase table names (`users`, `agents`, `departments`, `permission_scopes`, `scope_audit_logs`) with **double-quoted PascalCase columns** (`"Id"`, `"TargetType"`, `"TargetId"`, `"CreatedAt"`). Always double-quote column names inside procedure/function bodies.
- **Security:** Never hardcode connection strings, passwords, JWT secrets, or API keys in source files. Load credentials from environment variables or User Secrets.
- **Dual Database Support:** Both PostgreSQL (`afisol_hivep` via `Npgsql`) and Microsoft SQL Server (`afisol_hive` via `Microsoft.Data.SqlClient`) stored procedures must stay in parity for production features (`deploy/permission_scopes_sp.sql` and `deploy/afisol_hive_sqlserver.sql`).

---

## 4. UI Layout & Navigation Standards (Nifty Theme)

All new and updated frontend views in `AfisolHiveP/frontend/src/` MUST follow the **AFISOL Hive Nifty Theme** and the **Standard List View + Separate Create/Edit Page** pattern:

- **Strict Existing Theme Reuse:**
  - All views MUST reuse existing CSS tokens and classes from `frontend/src/index.css` (`--bg: #f1f4f9`, `--surface: #ffffff`, `--navy: #19356b`, `--border: #e2e8f0`, `--text: #000000`, `font-weight: 400 !important`, `.page-head`, `.panel`, `.data-table`, `.btn`, `.btn-primary`, `.btn-white`, `.btn-sm`, `.chat-search`) without changing existing colors, font weights, border radii, or visual theme styling.
- **Standard List View (`view` index screens, e.g., `AI Agents`):**
  - Flush `.page-head` header (`<h2>` title on the left + `.btn-white` primary action such as `+ Add Agent` on the right).
  - Full-width white `.data-table` card matching existing table styling with clickable rows (`clickable-row`: `cursor: pointer`, `--navy-light` `#eef4ff` hover/focus highlight, `Enter`/`Space` keyboard activation) navigating directly to Edit mode—no `Actions` column or inline row `Edit`/`Delete` buttons.
- **Separate Create / Edit Page Pattern (No Create/Edit Modals for Primary CRUD):**
  - Clicking `+ Add <Entity>` or clicking any table row on a primary resource (starting with **AI Agents**) MUST navigate to a dedicated full-page form view (e.g. `view === 'agent-form'`) inside `.workspace`, keeping the parent module highlighted in the left sidebar.
  - The separate page MUST include the flush `.page-head` (`Add Agent` / `Edit Agent` + `← Back to AI Agents` `.btn-white` button), a full-width (`width: 100%`) `.panel` using existing `.chat-search` inputs/selects and `.btn` / `.btn-primary` buttons without changing the existing Nifty theme, inline validation, and right-aligned footer actions (`Cancel` and `Save Agent`, with **`Delete Agent`** placed directly **between `Cancel` and `Save Agent`** in Edit mode `id > 0` only) returning cleanly to the List View.
  - Small centered modal popups MUST NOT be used for primary entity Create/Edit forms.

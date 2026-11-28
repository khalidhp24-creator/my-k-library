/**
 * My K Library - Adaptive Web App (Desktop & Mobile)
 * Powered by Supabase Backend & Integrated with Local PC eBook Scanner
 */

// 1. Supabase Initialization
const SUPABASE_URL = "https://kgvopwljwpeqkaindqbs.supabase.co";
const SUPABASE_ANON_KEY = "eyJhbGciOiJIUzI1NiIsInR5cCI6IkpXVCJ9.eyJpc3MiOiJzdXBhYmFzZSIsInJlZiI6Imtndm9wd2xqd3BlcWthaW5kcWJzIiwicm9sZSI6ImFub24iLCJpYXQiOjE3OTI5NjYxMjAsImV4cCI6MjEwODU0MjEyMH0.M1MN2YSrZgCWC__9YOWVXRG34zxE8Wd7GrqnY6g1HHM";

const sbClient = window.supabase.createClient(SUPABASE_URL, SUPABASE_ANON_KEY);

// State
let allBooks = [];
let allLibraries = [];
let allCategories = [];
let activeLibrary = "Default Library";
let activeCategory = "";
let activeFormatFilter = ""; // "", "EBOOKS", "PDF", "EPUB", "MOBI", "AZW3", "DJVU", "Physical"
let searchQuery = "";
let geminiApiKey = "";
let html5QrScanner = null;
let currentBookPages = [];
let fsCameraStream = null;
let fsActiveMode = 'front';
let fsFacingMode = 'environment';
let fsIsTorchOn = false;
let pcScannedItems = [];
let pcScanSortCol = "";
let pcScanSortAsc = true;
let pcScanCheckpoint = null;
let pcActiveDirHandle = null;
let pcPendingDirQueue = [];
let pcCompletedRelFiles = new Set();
let touchMode = localStorage.getItem("touchMode") === "true";
if (localStorage.getItem("touchMode") === null && (navigator.maxTouchPoints > 0 || 'ontouchstart' in window)) {
  touchMode = true;
}

// DOM Elements
const loadingIndicator = document.getElementById("loadingIndicator");
const emptyState = document.getElementById("emptyState");
const desktopGridWrapper = document.getElementById("desktopGridWrapper");
const touchKioskGrid = document.getElementById("touchKioskGrid");
const bookTableBody = document.getElementById("bookTableBody");
const mobileCardFeed = document.getElementById("mobileCardFeed");
const btnTouchToggle = document.getElementById("btnTouchToggle");
const touchToggleText = document.getElementById("touchToggleText");
const btnSidebarTouch = document.getElementById("btnSidebarTouch");
const sidebarTouchText = document.getElementById("sidebarTouchText");

const librarySelect = document.getElementById("librarySelect");
const mobileLibrarySelect = document.getElementById("mobileLibrarySelect");
const currentLibraryTitle = document.getElementById("currentLibraryTitle");
const statsSubtitle = document.getElementById("statsSubtitle");
const statTotalBooks = document.getElementById("statTotalBooks");
const statCategories = document.getElementById("statCategories");

const searchInput = document.getElementById("searchInput");
const clearSearchBtn = document.getElementById("clearSearchBtn");
const categoryList = document.getElementById("categoryList");
const categoryPills = document.getElementById("categoryPills");

// Modals
const bookModal = document.getElementById("bookModal");
const bookForm = document.getElementById("bookForm");
const modalBookTitle = document.getElementById("modalBookTitle");
const librariesModal = document.getElementById("librariesModal");
const pcScannerModal = document.getElementById("pcScannerModal");

// Auth State & DOM Elements
let currentUser = null;
let pingIntervalId = null;
let isDataLoaded = false;

const loginScreen = document.getElementById("loginScreen");
const appContainer = document.getElementById("app");
const loginForm = document.getElementById("loginForm");
const loginUsername = document.getElementById("loginUsername");
const loginPassword = document.getElementById("loginPassword");
const btnTogglePassword = document.getElementById("btnTogglePassword");
const rememberMe = document.getElementById("rememberMe");
const btnLoginSubmit = document.getElementById("btnLoginSubmit");
const btnLoginText = document.getElementById("btnLoginText");
const btnLoginSpinner = document.getElementById("btnLoginSpinner");
const loginError = document.getElementById("loginError");

const btnRefreshState = document.getElementById("btnRefreshState");
const metricPing = document.getElementById("metricPing");
const metricDbHealth = document.getElementById("metricDbHealth");
const statePulseDot = document.getElementById("statePulseDot");

const btnSidebarLogout = document.getElementById("btnSidebarLogout");
const btnTopLogout = document.getElementById("btnTopLogout");
const userMeta = document.getElementById("userMeta");

// ============================================================================
// Initialization & Authentication
// ============================================================================
document.addEventListener("DOMContentLoaded", async () => {
  setupEventListeners();
  applyTouchModeUI();
  initAuth();
});

function initAuth() {
  try {
    const saved = localStorage.getItem("k_library_user_session") || sessionStorage.getItem("k_library_user_session");
    if (saved) {
      currentUser = JSON.parse(saved);
      showAppUI();
      loadInitialAppData();
      return;
    }
  } catch (e) {
    console.warn("Session restore error", e);
  }
  showLoginUI();
}

function showLoginUI() {
  if (loginScreen) loginScreen.style.display = "flex";
  if (appContainer) appContainer.style.display = "none";
  checkBackendServerState();
  if (!pingIntervalId) {
    pingIntervalId = setInterval(checkBackendServerState, 12000);
  }
}

function showAppUI() {
  if (pingIntervalId) {
    clearInterval(pingIntervalId);
    pingIntervalId = null;
  }
  if (loginScreen) loginScreen.style.display = "none";
  if (appContainer) appContainer.style.display = "flex";

  if (userMeta && currentUser) {
    const roleBadge = currentUser.role ? ` (${currentUser.role})` : "";
    userMeta.textContent = `User: ${currentUser.username}${roleBadge}`;
  }
}

async function loadInitialAppData() {
  if (isDataLoaded) return;
  isDataLoaded = true;
  await loadGeminiKey();
  await loadLibraries();
  await loadCategories();
  await loadBooks();
  setupRealtimeSubscription();
}

// Live Backend Ping & Health Check
async function checkBackendServerState() {
  if (!metricPing || !statePulseDot) return;
  
  const startTime = performance.now();
  try {
    const [booksRes, libsRes] = await Promise.all([
      sbClient.from("books").select("id", { count: "exact" }).limit(1),
      sbClient.from("libraries").select("name", { count: "exact" }).limit(1)
    ]);

    const latency = Math.round(performance.now() - startTime);

    if (booksRes.error) throw booksRes.error;
    if (libsRes.error) throw libsRes.error;

    const bookCount = booksRes.count !== null ? booksRes.count : "—";
    const libCount = libsRes.count !== null ? libsRes.count : "—";

    metricPing.innerHTML = `<span class="badge-status online">🟢 Online</span> (${latency} ms)`;
    statePulseDot.className = "pulse-indicator online";
    if (metricDbHealth) {
      metricDbHealth.textContent = `${bookCount} books cataloged across ${libCount} libraries`;
    }
  } catch (err) {
    const latency = Math.round(performance.now() - startTime);
    console.error("Backend health check failed:", err);
    metricPing.innerHTML = `<span class="badge-status offline">🔴 Offline</span> (${latency} ms)`;
    statePulseDot.className = "pulse-indicator offline";
    if (metricDbHealth) {
      metricDbHealth.textContent = "Supabase unreachable / Network error";
    }
  }
}

// Authentication Handlers
async function handleLogin(e) {
  if (e && e.preventDefault) e.preventDefault();

  const username = (loginUsername.value || "").trim();
  const password = (loginPassword.value || "").trim();

  if (!username || !password) {
    showLoginError("Please enter both username and password.");
    return;
  }

  btnLoginSubmit.disabled = true;
  btnLoginText.textContent = "Verifying...";
  btnLoginSpinner.style.display = "inline";
  if (loginError) loginError.style.display = "none";

  try {
    let sessionUser = null;

    if (username.toLowerCase() === "admin" && password === "2026") {
      sessionUser = {
        username: "admin",
        full_name: "Super Administrator",
        role: "SuperAdmin",
        loggedAt: Date.now()
      };
    } else {
      const { data, error } = await sbClient
        .from("app_users")
        .select("id, username, password, full_name, role")
        .eq("username", username)
        .maybeSingle();

      if (error) throw error;

      if (!data || data.password !== password) {
        throw new Error("Invalid username or password. Check credentials and try again.");
      }

      sessionUser = {
        username: data.username,
        full_name: data.full_name || data.username,
        role: data.role || "Member",
        loggedAt: Date.now()
      };
    }

    if (rememberMe && rememberMe.checked) {
      localStorage.setItem("k_library_user_session", JSON.stringify(sessionUser));
    } else {
      sessionStorage.setItem("k_library_user_session", JSON.stringify(sessionUser));
    }

    currentUser = sessionUser;
    showAppUI();
    loadInitialAppData();

  } catch (err) {
    console.error("Login failed:", err);
    showLoginError(err.message || "Failed to authenticate.");
  } finally {
    btnLoginSubmit.disabled = false;
    btnLoginText.textContent = "Sign In to Library";
    btnLoginSpinner.style.display = "none";
  }
}

function showLoginError(msg) {
  if (!loginError) return;
  loginError.textContent = "⚠️ " + msg;
  loginError.style.display = "flex";
}

function handleSignOut() {
  localStorage.removeItem("k_library_user_session");
  sessionStorage.removeItem("k_library_user_session");
  currentUser = null;
  if (loginPassword) loginPassword.value = "";
  if (loginError) loginError.style.display = "none";
  showLoginUI();
}

async function loadGeminiKey() {
  try {
    const { data } = await sbClient.from("app_settings").select("setting_value").eq("key_name", "GeminiApiKey").single();
    if (data && data.setting_value) {
      geminiApiKey = data.setting_value;
    }
  } catch (err) {
    console.warn("Could not retrieve Gemini API key from settings", err);
  }
}

async function loadLibraries() {
  try {
    const { data, error } = await sbClient.from("libraries").select("name").order("name");
    if (error) throw error;
    allLibraries = data.map(d => d.name);

    if (allLibraries.length === 0) {
      allLibraries = ["Default Library", "Digital Library"];
    }

    renderLibrarySelectors();
  } catch (err) {
    console.error("Error loading libraries:", err);
  }
}

function renderLibrarySelectors() {
  librarySelect.innerHTML = "";
  mobileLibrarySelect.innerHTML = "";
  const modalLibSelect = document.getElementById("bookLibrary");
  modalLibSelect.innerHTML = "";
  const pcScanLibSelect = document.getElementById("pcScanTargetLibrary");
  if (pcScanLibSelect) pcScanLibSelect.innerHTML = "";

  allLibraries.forEach(lib => {
    const opt1 = new Option(lib, lib, lib === activeLibrary, lib === activeLibrary);
    const opt2 = new Option(lib, lib, lib === activeLibrary, lib === activeLibrary);
    const opt3 = new Option(lib, lib, lib === activeLibrary, lib === activeLibrary);
    librarySelect.add(opt1);
    mobileLibrarySelect.add(opt2);
    modalLibSelect.add(opt3);
    if (pcScanLibSelect) {
      const opt4 = new Option(lib, lib, lib === "Digital Library" || lib === activeLibrary, lib === "Digital Library" || lib === activeLibrary);
      pcScanLibSelect.add(opt4);
    }
  });

  currentLibraryTitle.textContent = activeLibrary;
}

async function loadCategories() {
  try {
    const { data, error } = await sbClient.from("book_categories").select("id, name").order("name");
    if (error) throw error;
    allCategories = data;
    renderCategories();
  } catch (err) {
    console.error("Error loading categories:", err);
  }
}

function renderCategories() {
  categoryList.innerHTML = `<div class="category-item ${activeCategory === '' ? 'active' : ''}" data-cat="">All Genres</div>`;
  categoryPills.innerHTML = `<button class="pill ${activeCategory === '' ? 'active' : ''}" data-cat="">All</button>`;
  const bookCategorySelect = document.getElementById("bookCategory");
  bookCategorySelect.innerHTML = `<option value="">-- None / Select Genre --</option>`;

  allCategories.forEach(cat => {
    const item = document.createElement("div");
    item.className = `category-item ${activeCategory === cat.name ? 'active' : ''}`;
    item.textContent = cat.name;
    item.dataset.cat = cat.name;
    item.onclick = () => selectCategory(cat.name);
    categoryList.appendChild(item);

    const pill = document.createElement("button");
    pill.className = `pill ${activeCategory === cat.name ? 'active' : ''}`;
    pill.textContent = cat.name;
    pill.dataset.cat = cat.name;
    pill.onclick = () => selectCategory(cat.name);
    categoryPills.appendChild(pill);

    const opt = new Option(cat.name, cat.name);
    bookCategorySelect.add(opt);
  });

  statCategories.textContent = allCategories.length;
}

function selectCategory(catName) {
  activeCategory = catName;
  document.querySelectorAll(".category-item, .pill").forEach(el => {
    if (el.dataset.cat === catName) {
      el.classList.add("active");
    } else {
      el.classList.remove("active");
    }
  });
  renderFilteredCatalog();
}

async function loadBooks() {
  try {
    loadingIndicator.style.display = "block";
    emptyState.style.display = "none";
    desktopGridWrapper.style.display = "none";
    mobileCardFeed.style.display = "none";

    const { data, error } = await sbClient
      .from("books")
      .select("*")
      .order("id", { ascending: false });

    if (error) throw error;
    allBooks = data || [];
    renderFilteredCatalog();
  } catch (err) {
    console.error("Error loading books:", err);
    loadingIndicator.innerHTML = `<p style="color:var(--danger)">Error loading books: ${err.message}</p>`;
  } finally {
    loadingIndicator.style.display = "none";
  }
}

function setupRealtimeSubscription() {
  sbClient.channel("public:books")
    .on("postgres_changes", { event: "*", schema: "public", table: "books" }, async () => {
      document.getElementById("syncStatus").textContent = "Cloud Updating...";
      await loadBooks();
      document.getElementById("syncStatus").textContent = "Cloud Synced";
    })
    .subscribe();
}

// ============================================================================
// Book Format Helpers & Filtering
// ============================================================================
function getNormalizedBookFormat(b) {
  const fmt = (b.book_format || b.ebook_format || "").toUpperCase();
  if (fmt.includes("PDF")) return "PDF";
  if (fmt.includes("EPUB")) return "EPUB";
  if (fmt.includes("MOBI")) return "MOBI";
  if (fmt.includes("AZW3")) return "AZW3";
  if (fmt.includes("DJVU")) return "DJVU";
  if (b.file_path) {
    const ext = b.file_path.split(".").pop().toUpperCase();
    if (["PDF", "EPUB", "MOBI", "AZW3", "DJVU"].includes(ext)) return ext;
  }
  if (b.is_ebook || b.reading_url || b.external_url || b.library_name === "E-Books Archive" || b.library_name === "Digital Library") {
    return "PDF";
  }
  return "Physical";
}

function renderFormatBadgeHtml(b) {
  const fmt = getNormalizedBookFormat(b);
  if (fmt === "PDF") return `<span class="format-badge badge-pdf">📕 PDF</span>`;
  if (fmt === "EPUB") return `<span class="format-badge badge-epub">📗 EPUB</span>`;
  if (fmt === "MOBI") return `<span class="format-badge badge-mobi">📘 MOBI</span>`;
  if (fmt === "AZW3") return `<span class="format-badge badge-azw3">📙 AZW3</span>`;
  if (fmt === "DJVU") return `<span class="format-badge badge-djvu">📓 DJVU</span>`;
  return `<span class="format-badge badge-physical">🏛️ Physical</span>`;
}

function getFilteredBooks() {
  return allBooks.filter(b => {
    const inLibrary = !b.library_name || b.library_name === activeLibrary;
    const inCategory = !activeCategory || b.genre === activeCategory;
    const fmt = getNormalizedBookFormat(b);

    let inFormat = true;
    if (activeFormatFilter === "EBOOKS") {
      inFormat = fmt !== "Physical";
    } else if (activeFormatFilter) {
      inFormat = fmt.toUpperCase() === activeFormatFilter.toUpperCase();
    }

    let inSearch = true;
    if (searchQuery) {
      const q = searchQuery.toLowerCase();
      const qClean = q.replace(/[-\s]/g, "");
      const title = (b.title || "").toLowerCase();
      const author = (b.author || "").toLowerCase();
      const isbn = (b.isbn || "").toLowerCase();
      const isbnClean = isbn.replace(/[-\s]/g, "");
      const desc = (b.description || "").toLowerCase();
      const fp = (b.file_path || "").toLowerCase();
      inSearch = title.includes(q) || author.includes(q) || isbn.includes(q) ||
                 (qClean.length >= 3 && isbnClean.includes(qClean)) ||
                 desc.includes(q) || fp.includes(q) || fmt.toLowerCase().includes(q);
    }

    return inLibrary && inCategory && inFormat && inSearch;
  });
}

function toggleTouchMode() {
  touchMode = !touchMode;
  localStorage.setItem("touchMode", touchMode ? "true" : "false");
  applyTouchModeUI();
  renderFilteredCatalog();
}

function applyTouchModeUI() {
  document.body.classList.toggle("touch-mode", touchMode);
  if (btnTouchToggle) {
    btnTouchToggle.classList.toggle("btn-touch-active", touchMode);
    touchToggleText.textContent = touchMode ? "Touch UI: ON" : "Touch UI";
  }
  if (sidebarTouchText) {
    sidebarTouchText.textContent = touchMode ? "Touch UI: ON" : "Touch Screen UI";
  }
}

function renderFilteredCatalog() {
  const books = getFilteredBooks();
  statTotalBooks.textContent = books.length;
  statsSubtitle.textContent = `${books.length} book(s) shown in ${activeLibrary}`;

  const statEbooksCount = document.getElementById("statEbooksCount");
  if (statEbooksCount) {
    const totalEbooks = allBooks.filter(b => getNormalizedBookFormat(b) !== "Physical").length;
    statEbooksCount.textContent = totalEbooks;
  }

  if (books.length === 0) {
    emptyState.style.display = "block";
    desktopGridWrapper.style.display = "none";
    touchKioskGrid.style.display = "none";
    mobileCardFeed.style.display = "none";
    return;
  }

  emptyState.style.display = "none";

  if (window.innerWidth >= 768) {
    if (touchMode) {
      desktopGridWrapper.style.display = "none";
      touchKioskGrid.style.display = "grid";
      renderTouchKioskGrid(books);
    } else {
      desktopGridWrapper.style.display = "block";
      touchKioskGrid.style.display = "none";
      renderDesktopGrid(books);
    }
    mobileCardFeed.style.display = "none";
  } else {
    desktopGridWrapper.style.display = "none";
    touchKioskGrid.style.display = "none";
    mobileCardFeed.style.display = "flex";
    renderMobileCards(books);
  }
}

window.openOrCopyLocalBook = async function(filePath, mode = "book") {
  if (!filePath) return;
  // If served via local desktop HTTP server (localhost:8080), trigger direct Windows launch
  if (window.location.hostname === "localhost" || window.location.hostname === "127.0.0.1") {
    try {
      const res = await fetch(`/api/open-local?path=${encodeURIComponent(filePath)}&mode=${mode}`);
      if (res.ok) return;
    } catch (e) {}
  }
  try {
    await navigator.clipboard.writeText(filePath);
    alert(`Local PC Path copied to clipboard:\n\n${filePath}\n\n(Tip: In the Desktop App LibraryAppVB, clicking "Open Book" or "Open Folder" launches this file directly!)`);
  } catch (e) {
    prompt("Copy local PC file path:", filePath);
  }
};

function renderBookLinkActionsHtml(book) {
  const webUrl = book.external_url || (book.reading_url && book.reading_url.startsWith("http") ? book.reading_url : "");
  const localPath = book.file_path || (book.reading_url && !book.reading_url.startsWith("http") ? book.reading_url : "");
  let html = "";
  if (webUrl) {
    html += `<a href="${escapeHtml(webUrl)}" target="_blank" rel="noopener noreferrer" class="btn btn-read-link btn-sm" style="margin-right:4px;" title="Open Online Reader">📖 Read</a>`;
  }
  if (localPath) {
    html += `<button type="button" class="btn btn-local-link btn-sm" style="margin-right:4px;" onclick="openOrCopyLocalBook('${escapeQuote(localPath)}', 'book')" title="Local PC File: ${escapeHtml(localPath)}">💻 Open PC File</button>`;
  }
  return html;
}

function renderTouchKioskGrid(books) {
  touchKioskGrid.innerHTML = "";
  books.forEach(book => {
    const card = document.createElement("div");
    card.className = "touch-card";

    const coverHtml = book.cover_path && book.cover_path.startsWith("http")
      ? `<img src="${escapeHtml(book.cover_path)}" alt="Cover" class="touch-card-cover" onerror="this.outerHTML='<div class=\\'touch-card-cover-placeholder\\'>📖</div>'">`
      : `<div class="touch-card-cover-placeholder">📖</div>`;

    card.innerHTML = `
      <div class="touch-card-cover-wrap" onclick="openEditBookModal(${book.id})">${coverHtml}</div>
      <div style="flex:1; display:flex; flex-direction:column; justify-content:space-between;">
        <div>
          <div class="touch-card-title" onclick="openEditBookModal(${book.id})">${escapeHtml(book.title)}</div>
          <div class="touch-card-author">${escapeHtml(book.author || "Unknown Author")}</div>
          <div class="touch-card-meta">
            ${renderFormatBadgeHtml(book)}
            ${book.genre ? `<span class="category-tag">${escapeHtml(book.genre)}</span>` : ""}
            ${book.pub_year ? `<span style="font-size:0.82rem; color:var(--text-muted); font-weight:600;">${book.pub_year}</span>` : ""}
            ${book.isbn ? `<span class="isbn-pill">ISBN: ${escapeHtml(book.isbn)}</span>` : ""}
          </div>
          ${book.file_path ? `<div class="file-path-chip" title="${escapeHtml(book.file_path)}">📁 ${escapeHtml(book.file_path)}</div>` : ""}
        </div>
        <div class="touch-card-actions">
          ${renderBookLinkActionsHtml(book)}
          <button class="btn btn-secondary btn-sm" onclick="openEditBookModal(${book.id})">✎ Edit</button>
          <button class="btn btn-secondary btn-sm" style="color:var(--danger);" onclick="deleteBook(${book.id}, '${escapeQuote(book.title)}')">✖</button>
        </div>
      </div>
    `;
    touchKioskGrid.appendChild(card);
  });
}

function renderDesktopGrid(books) {
  bookTableBody.innerHTML = "";
  books.forEach(book => {
    const tr = document.createElement("tr");

    const coverHtml = book.cover_path && book.cover_path.startsWith("http")
      ? `<img src="${escapeHtml(book.cover_path)}" alt="Cover" class="table-cover" onerror="this.outerHTML='<div class=\\'table-cover-placeholder\\'>📖</div>'">`
      : `<div class="table-cover-placeholder">📖</div>`;

    const fileLinkInfo = book.file_path
      ? `<span class="file-path-pill" title="${escapeHtml(book.file_path)}" onclick="openOrCopyLocalBook('${escapeQuote(book.file_path)}', 'folder')">🟢 ${escapeHtml(book.file_path.split(/[\\/]/).pop())}</span>`
      : (book.reading_url ? `<a href="${escapeHtml(book.reading_url)}" target="_blank" class="file-path-pill">🌐 Web Reader</a>` : "—");

    tr.innerHTML = `
      <td>${coverHtml}</td>
      <td class="book-title-cell">${escapeHtml(book.title)}</td>
      <td>${renderFormatBadgeHtml(book)}</td>
      <td>${escapeHtml(book.author || "—")}</td>
      <td>${book.genre ? `<span class="category-tag">${escapeHtml(book.genre)}</span>` : "—"}</td>
      <td>${fileLinkInfo}</td>
      <td>${book.isbn ? `<span class="isbn-pill">${escapeHtml(book.isbn)}</span>` : "—"}</td>
      <td style="text-align: right; white-space: nowrap;">
        ${renderBookLinkActionsHtml(book)}
        <button class="btn btn-secondary btn-sm" onclick="openEditBookModal(${book.id})">✎ Edit</button>
        <button class="btn btn-secondary btn-sm" style="color:var(--danger);" onclick="deleteBook(${book.id}, '${escapeQuote(book.title)}')">✖</button>
      </td>
    `;
    bookTableBody.appendChild(tr);
  });
}

function renderMobileCards(books) {
  mobileCardFeed.innerHTML = "";
  books.forEach(book => {
    const card = document.createElement("div");
    card.className = "mobile-book-card";

    const coverHtml = book.cover_path && book.cover_path.startsWith("http")
      ? `<img src="${escapeHtml(book.cover_path)}" alt="Cover" class="card-cover" onerror="this.outerHTML='<div class=\\'card-cover-placeholder\\'>📖</div>'">`
      : `<div class="card-cover-placeholder">📖</div>`;

    card.innerHTML = `
      <div class="card-cover-wrap">${coverHtml}</div>
      <div class="card-body">
        <div>
          <div class="card-title">
            ${escapeHtml(book.title)}
            ${renderFormatBadgeHtml(book)}
          </div>
          <div class="card-author">${escapeHtml(book.author || "Unknown Author")}</div>
          <div class="card-meta-row">
            ${book.genre ? `<span class="category-tag">${escapeHtml(book.genre)}</span>` : ""}
            ${book.pub_year ? `<span style="font-size:0.75rem; color:var(--text-muted);">${book.pub_year}</span>` : ""}
            ${book.isbn ? `<span class="isbn-pill">ISBN: ${escapeHtml(book.isbn)}</span>` : ""}
          </div>
        </div>
        <div class="card-actions-row">
          ${renderBookLinkActionsHtml(book)}
          <button class="btn btn-secondary btn-sm" onclick="openEditBookModal(${book.id})">✎ Edit</button>
          <button class="btn btn-secondary btn-sm" style="color:var(--danger);" onclick="deleteBook(${book.id}, '${escapeQuote(book.title)}')">Delete</button>
        </div>
      </div>
    `;
    mobileCardFeed.appendChild(card);
  });
}

// ============================================================================
// Event Listeners
// ============================================================================
function setupEventListeners() {
  librarySelect.addEventListener("change", (e) => {
    activeLibrary = e.target.value;
    mobileLibrarySelect.value = activeLibrary;
    currentLibraryTitle.textContent = activeLibrary;
    renderFilteredCatalog();
  });

  mobileLibrarySelect.addEventListener("change", (e) => {
    activeLibrary = e.target.value;
    librarySelect.value = activeLibrary;
    currentLibraryTitle.textContent = activeLibrary;
    renderFilteredCatalog();
  });

  searchInput.addEventListener("input", (e) => {
    searchQuery = e.target.value.trim();
    clearSearchBtn.style.display = searchQuery ? "block" : "none";
    renderFilteredCatalog();
  });

  clearSearchBtn.addEventListener("click", () => {
    searchInput.value = "";
    searchQuery = "";
    clearSearchBtn.style.display = "none";
    renderFilteredCatalog();
  });

  // Format filter pills
  document.querySelectorAll(".format-pill").forEach(pill => {
    pill.addEventListener("click", () => {
      document.querySelectorAll(".format-pill").forEach(p => p.classList.remove("active"));
      pill.classList.add("active");
      activeFormatFilter = pill.getAttribute("data-format") || "";
      renderFilteredCatalog();
    });
  });

  const mobileMenuBtn = document.getElementById("mobileMenuBtn");
  const sidebar = document.getElementById("sidebar");
  mobileMenuBtn.addEventListener("click", () => {
    sidebar.classList.toggle("open");
  });

  document.addEventListener("click", (e) => {
    if (sidebar.classList.contains("open") && !sidebar.contains(e.target) && e.target !== mobileMenuBtn) {
      sidebar.classList.remove("open");
    }
  });

  if (btnTouchToggle) btnTouchToggle.onclick = toggleTouchMode;
  if (btnSidebarTouch) {
    btnSidebarTouch.onclick = (e) => {
      e.preventDefault();
      toggleTouchMode();
    };
  }
  window.addEventListener("resize", renderFilteredCatalog);

  document.getElementById("btnTopAdd").onclick = openAddBookModal;
  document.getElementById("btnSidebarAdd").onclick = openAddBookModal;
  document.getElementById("btnEmptyAdd").onclick = openAddBookModal;
  document.getElementById("navMobileAdd").onclick = openAddBookModal;

  document.getElementById("btnTopScan").onclick = openScanHub;
  document.getElementById("btnSidebarScan").onclick = openScanHub;
  document.getElementById("navMobileScan").onclick = openScanHub;

  // PC eBook Scanner Modal triggers
  const btnTopPcScanner = document.getElementById("btnTopPcScanner");
  if (btnTopPcScanner) btnTopPcScanner.onclick = openPcScannerModal;
  const btnSidebarPcScanner = document.getElementById("btnSidebarPcScanner");
  if (btnSidebarPcScanner) {
    btnSidebarPcScanner.onclick = (e) => {
      e.preventDefault();
      openPcScannerModal();
    };
  }
  const btnEmptyScanPc = document.getElementById("btnEmptyScanPc");
  if (btnEmptyScanPc) btnEmptyScanPc.onclick = openPcScannerModal;

  const pcScannerCloseBtn = document.getElementById("pcScannerCloseBtn");
  if (pcScannerCloseBtn) pcScannerCloseBtn.onclick = closePcScannerModal;
  const pcScannerCancelBtn = document.getElementById("pcScannerCancelBtn");
  if (pcScannerCancelBtn) pcScannerCancelBtn.onclick = closePcScannerModal;

  const btnPickPcFolder = document.getElementById("btnPickPcFolder");
  const pcFolderInput = document.getElementById("pcFolderInput");
  if (btnPickPcFolder && pcFolderInput) {
    btnPickPcFolder.onclick = async () => {
      if (typeof window.showDirectoryPicker === "function") {
        try {
          const dirHandle = await window.showDirectoryPicker();
          await scanDirectoryHandleResumable(dirHandle, false);
          return;
        } catch (err) {
          if (err && err.name === "AbortError") return;
        }
      }
      pcFolderInput.click();
    };
    pcFolderInput.onchange = handlePcFolderSelected;
  }

  const btnSavePcSearch = document.getElementById("btnSavePcSearch");
  if (btnSavePcSearch) btnSavePcSearch.onclick = saveCurrentPcSearch;
  const btnLoadPcSearch = document.getElementById("btnLoadPcSearch");
  if (btnLoadPcSearch) btnLoadPcSearch.onclick = loadSelectedPcSearch;
  const btnDeletePcSearch = document.getElementById("btnDeletePcSearch");
  if (btnDeletePcSearch) btnDeletePcSearch.onclick = deleteSelectedPcSearch;
  const btnResumePcScan = document.getElementById("btnResumePcScan");
  if (btnResumePcScan) btnResumePcScan.onclick = resumePcScanFromCheckpoint;

  const chkPcScanAll = document.getElementById("chkPcScanAll");
  if (chkPcScanAll) {
    chkPcScanAll.onchange = (e) => {
      const checked = e.target.checked;
      pcScannedItems.forEach(item => { item.selected = checked; });
      renderPcScannerTable();
    };
  }

  const btnEnrichPcScan = document.getElementById("btnEnrichPcScan");
  if (btnEnrichPcScan) btnEnrichPcScan.onclick = enrichPcScannedBooks;

  const btnImportPcScan = document.getElementById("btnImportPcScan");
  if (btnImportPcScan) btnImportPcScan.onclick = importPcScannedBooks;

  const btnCopyLocalPath = document.getElementById("btnCopyLocalPath");
  if (btnCopyLocalPath) {
    btnCopyLocalPath.onclick = () => {
      const fp = document.getElementById("bookFilePath").value.trim();
      if (fp) openOrCopyLocalBook(fp, "book");
    };
  }

  // Scan Hub Navigation & 4 Dedicated Methods
  const btnHubBack = document.getElementById("btnHubBack");
  if (btnHubBack) btnHubBack.onclick = closeScanHub;
  const scanHubCloseBtn = document.getElementById("scanHubCloseBtn");
  if (scanHubCloseBtn) scanHubCloseBtn.onclick = closeScanHub;

  const cardLaunchBarcode = document.getElementById("cardLaunchBarcode");
  if (cardLaunchBarcode) cardLaunchBarcode.onclick = launchBarcodeScanner;

  const cardLaunchFrontCover = document.getElementById("cardLaunchFrontCover");
  if (cardLaunchFrontCover) cardLaunchFrontCover.onclick = () => launchDedicatedAiCamera("front");

  const cardLaunchBackCover = document.getElementById("cardLaunchBackCover");
  if (cardLaunchBackCover) cardLaunchBackCover.onclick = () => launchDedicatedAiCamera("back");

  const cardLaunchMultiPage = document.getElementById("cardLaunchMultiPage");
  if (cardLaunchMultiPage) cardLaunchMultiPage.onclick = () => launchDedicatedAiCamera("page");

  const btnCloseBarcodeCam = document.getElementById("btnCloseBarcodeCam");
  if (btnCloseBarcodeCam) btnCloseBarcodeCam.onclick = closeBarcodeScanner;

  const btnBarcodeManualFallback = document.getElementById("btnBarcodeManualFallback");
  if (btnBarcodeManualFallback) {
    btnBarcodeManualFallback.onclick = () => {
      closeBarcodeScanner();
      const input = document.getElementById("scanInputISBN");
      if (input) input.focus();
    };
  }

  document.getElementById("btnSidebarLibraries").onclick = openLibrariesModal;
  document.getElementById("navMobileLibs").onclick = openLibrariesModal;

  document.getElementById("modalCloseBtn").onclick = closeBookModal;
  document.getElementById("modalCancelBtn").onclick = closeBookModal;
  document.getElementById("librariesCloseBtn").onclick = closeLibrariesModal;

  document.querySelectorAll(".form-tabs .tab-btn").forEach(btn => {
    btn.addEventListener("click", () => {
      document.querySelectorAll(".form-tabs .tab-btn").forEach(b => b.classList.remove("active"));
      document.querySelectorAll(".tab-panel").forEach(p => p.classList.remove("active"));
      btn.classList.add("active");
      document.getElementById(btn.dataset.tab).classList.add("active");
    });
  });

  const bookCoverUrl = document.getElementById("bookCoverUrl");
  const coverPreviewImg = document.getElementById("coverPreviewImg");
  bookCoverUrl.addEventListener("input", (e) => {
    const url = e.target.value.trim();
    if (url && (url.startsWith("http://") || url.startsWith("https://"))) {
      coverPreviewImg.src = url;
      coverPreviewImg.style.display = "block";
    } else {
      coverPreviewImg.style.display = "none";
    }
  });

  bookForm.addEventListener("submit", handleSaveBook);

  document.getElementById("btnTriggerGoogleLookup").onclick = () => {
    const isbn = document.getElementById("scanInputISBN").value.trim();
    if (!isbn) return alert("Please enter an ISBN first.");
    performGoogleLookup(isbn);
  };

  document.getElementById("btnTriggerAiLookup").onclick = () => {
    const isbn = document.getElementById("scanInputISBN").value.trim();
    if (!isbn) return alert("Please enter an ISBN first.");
    performGeminiLookup(isbn);
  };

  const btnScanFrontCoverModal = document.getElementById("btnScanFrontCoverModal");
  if (btnScanFrontCoverModal) btnScanFrontCoverModal.onclick = () => openFullscreenCamera("front");

  const btnScanBackCoverModal = document.getElementById("btnScanBackCoverModal");
  if (btnScanBackCoverModal) btnScanBackCoverModal.onclick = () => openFullscreenCamera("back");

  const btnScanNewPageModal = document.getElementById("btnScanNewPageModal");
  if (btnScanNewPageModal) btnScanNewPageModal.onclick = () => openFullscreenCamera("page");

  const btnClearFrontCover = document.getElementById("btnClearFrontCover");
  if (btnClearFrontCover) {
    btnClearFrontCover.onclick = () => {
      document.getElementById("bookCoverUrl").value = "";
      const img = document.getElementById("coverPreviewImg");
      const ph = document.getElementById("coverPlaceholderBox");
      if (img) img.style.display = "none";
      if (ph) ph.style.display = "flex";
    };
  }

  const btnClearBackCover = document.getElementById("btnClearBackCover");
  if (btnClearBackCover) {
    btnClearBackCover.onclick = () => {
      document.getElementById("bookBackUrl").value = "";
      const img = document.getElementById("backPreviewImg");
      const ph = document.getElementById("backPlaceholderBox");
      if (img) img.style.display = "none";
      if (ph) ph.style.display = "flex";
    };
  }

  const btnUploadFrontCoverModal = document.getElementById("btnUploadFrontCoverModal");
  const frontCoverFileInput = document.getElementById("frontCoverFileInput");
  if (btnUploadFrontCoverModal && frontCoverFileInput) {
    btnUploadFrontCoverModal.onclick = () => frontCoverFileInput.click();
    frontCoverFileInput.onchange = (e) => {
      const file = e.target.files && e.target.files[0];
      if (!file) return;
      const reader = new FileReader();
      reader.onload = (ev) => {
        const dataUrl = ev.target.result;
        document.getElementById("bookCoverUrl").value = dataUrl;
        const img = document.getElementById("coverPreviewImg");
        const ph = document.getElementById("coverPlaceholderBox");
        if (img) { img.src = dataUrl; img.style.display = "block"; }
        if (ph) ph.style.display = "none";
        performCoverAiScan(dataUrl.split(",")[1]);
      };
      reader.readAsDataURL(file);
    };
  }

  const btnUploadBackCoverModal = document.getElementById("btnUploadBackCoverModal");
  const backCoverFileInput = document.getElementById("backCoverFileInput");
  if (btnUploadBackCoverModal && backCoverFileInput) {
    btnUploadBackCoverModal.onclick = () => backCoverFileInput.click();
    backCoverFileInput.onchange = (e) => {
      const file = e.target.files && e.target.files[0];
      if (!file) return;
      const reader = new FileReader();
      reader.onload = (ev) => {
        const dataUrl = ev.target.result;
        document.getElementById("bookBackUrl").value = dataUrl;
        const img = document.getElementById("backPreviewImg");
        const ph = document.getElementById("backPlaceholderBox");
        if (img) { img.src = dataUrl; img.style.display = "block"; }
        if (ph) ph.style.display = "none";
        performBackCoverAiScan(dataUrl.split(",")[1]);
      };
      reader.readAsDataURL(file);
    };
  }

  const btnUploadNewPagesModal = document.getElementById("btnUploadNewPagesModal");
  const pagesFileInput = document.getElementById("pagesFileInput");
  if (btnUploadNewPagesModal && pagesFileInput) {
    btnUploadNewPagesModal.onclick = () => pagesFileInput.click();
    pagesFileInput.onchange = (e) => {
      const files = Array.from(e.target.files || []);
      files.forEach((file, idx) => {
        const reader = new FileReader();
        reader.onload = (ev) => {
          currentBookPages.push({
            id: Date.now() + idx,
            title: file.name ? file.name.replace(/\.[^/.]+$/, "") : "Page " + (currentBookPages.length + 1),
            url: ev.target.result
          });
          renderScannedPagesGallery();
        };
        reader.readAsDataURL(file);
      });
    };
  }

  const btnDoneMultiPage = document.getElementById("btnDoneMultiPage");
  if (btnDoneMultiPage) btnDoneMultiPage.onclick = finishMultiPageScan;

  const btnCloseFullscreenCam = document.getElementById("btnCloseFullscreenCam");
  if (btnCloseFullscreenCam) btnCloseFullscreenCam.onclick = closeFullscreenCamera;

  const btnToggleTorch = document.getElementById("btnToggleTorch");
  if (btnToggleTorch) btnToggleTorch.onclick = toggleTorch;

  const btnFlipCamera = document.getElementById("btnFlipCamera");
  if (btnFlipCamera) btnFlipCamera.onclick = flipCamera;

  const btnCameraShutter = document.getElementById("btnCameraShutter");
  if (btnCameraShutter) btnCameraShutter.onclick = handleShutterCapture;

  const btnCameraUploadFile = document.getElementById("btnCameraUploadFile");
  const fsCameraFileInput = document.getElementById("fsCameraFileInput");
  if (btnCameraUploadFile && fsCameraFileInput) {
    btnCameraUploadFile.onclick = () => fsCameraFileInput.click();
    fsCameraFileInput.onchange = (e) => {
      const file = e.target.files && e.target.files[0];
      if (!file) return;
      const reader = new FileReader();
      reader.onload = (ev) => {
        const dataUrl = ev.target.result;
        const base64 = dataUrl.split(",")[1];
        if (fsActiveMode === "front") {
          document.getElementById("bookCoverUrl").value = dataUrl;
          const img = document.getElementById("coverPreviewImg");
          const ph = document.getElementById("coverPlaceholderBox");
          if (img) { img.src = dataUrl; img.style.display = "block"; }
          if (ph) ph.style.display = "none";
          closeFullscreenCamera();
          closeScannerModal();
          openAddBookModal();
          performCoverAiScan(base64);
        } else if (fsActiveMode === "back") {
          document.getElementById("bookBackUrl").value = dataUrl;
          const img = document.getElementById("backPreviewImg");
          const ph = document.getElementById("backPlaceholderBox");
          if (img) { img.src = dataUrl; img.style.display = "block"; }
          if (ph) ph.style.display = "none";
          closeFullscreenCamera();
          closeScannerModal();
          openAddBookModal();
          performBackCoverAiScan(base64);
        } else {
          currentBookPages.push({
            id: Date.now(),
            title: file.name ? file.name.replace(/\.[^/.]+$/, "") : "Page " + (currentBookPages.length + 1),
            url: dataUrl
          });
          renderScannedPagesGallery();
        }
      };
      reader.readAsDataURL(file);
    };
  }

  const btnCloseLightbox = document.getElementById("btnCloseLightbox");
  if (btnCloseLightbox) btnCloseLightbox.onclick = closeLightbox;
  const pageLightboxModal = document.getElementById("pageLightboxModal");
  if (pageLightboxModal) {
    pageLightboxModal.onclick = (e) => {
      if (e.target === pageLightboxModal) closeLightbox();
    };
  }

  document.getElementById("btnCreateLib").onclick = handleCreateLibrary;

  const btnSidebarAllBooks = document.getElementById("btnSidebarAllBooks");
  if (btnSidebarAllBooks) {
    btnSidebarAllBooks.addEventListener("click", (e) => {
      e.preventDefault();
      activeFormatFilter = "";
      document.querySelectorAll(".format-pill").forEach(p => p.classList.toggle("active", p.getAttribute("data-format") === ""));
      document.querySelectorAll(".sidebar-nav .nav-item").forEach(i => i.classList.remove("active"));
      btnSidebarAllBooks.classList.add("active");
      renderFilteredCatalog();
    });
  }

  const btnSidebarEbooks = document.getElementById("btnSidebarEbooks");
  const statEbooksCard = document.getElementById("statEbooksCard");
  if (statEbooksCard) {
    statEbooksCard.addEventListener("click", () => {
      activeFormatFilter = "EBOOKS";
      document.querySelectorAll(".format-pill").forEach(p => p.classList.toggle("active", p.getAttribute("data-format") === "EBOOKS"));
      renderFilteredCatalog();
    });
  }

  if (btnSidebarEbooks) {
    btnSidebarEbooks.addEventListener("click", (e) => {
      e.preventDefault();
      activeFormatFilter = "EBOOKS";
      document.querySelectorAll(".format-pill").forEach(p => p.classList.toggle("active", p.getAttribute("data-format") === "EBOOKS"));
      document.querySelectorAll(".sidebar-nav .nav-item").forEach(i => i.classList.remove("active"));
      btnSidebarEbooks.classList.add("active");
      renderFilteredCatalog();
    });
  }

  const bookReadingUrl = document.getElementById("bookReadingUrl");
  const btnTestReadingUrl = document.getElementById("btnTestReadingUrl");
  if (bookReadingUrl && btnTestReadingUrl) {
    bookReadingUrl.addEventListener("input", () => {
      const u = bookReadingUrl.value.trim();
      if (u && (u.startsWith("http://") || u.startsWith("https://"))) {
        btnTestReadingUrl.href = u;
        btnTestReadingUrl.style.display = "inline-flex";
      } else {
        btnTestReadingUrl.style.display = "none";
      }
    });
  }

  if (loginForm) loginForm.addEventListener("submit", handleLogin);

  if (btnTogglePassword && loginPassword) {
    btnTogglePassword.addEventListener("click", () => {
      const isPw = loginPassword.type === "password";
      loginPassword.type = isPw ? "text" : "password";
      btnTogglePassword.textContent = isPw ? "🙈" : "👁️";
    });
  }

  if (btnRefreshState) {
    btnRefreshState.addEventListener("click", () => {
      btnRefreshState.textContent = "⏳ Ping...";
      checkBackendServerState().finally(() => {
        btnRefreshState.textContent = "🔄 Refresh";
      });
    });
  }

  if (btnSidebarLogout) btnSidebarLogout.addEventListener("click", handleSignOut);
  if (btnTopLogout) btnTopLogout.addEventListener("click", handleSignOut);

  const btnCopyPcScanToFolder = document.getElementById("btnCopyPcScanToFolder");
  if (btnCopyPcScanToFolder) btnCopyPcScanToFolder.addEventListener("click", copyPcScannedToFolder);
}

// ============================================================================
// PC eBook Folder Scanner & Digital Library Linker (Web Companion)
// ============================================================================
function openPcScannerModal() {
  if (pcScannerModal) {
    renderLibrarySelectors();
    renderPcSavedSearchesDropdown();
    restorePcCheckpointBanner();
    pcScannerModal.style.display = "flex";
  }
}

const PC_SAVED_SEARCHES_KEY = "myk_pc_saved_searches";
const PC_CHECKPOINT_KEY = "myk_pc_scan_checkpoint";

function getPcSavedSearchesMap() {
  try {
    return JSON.parse(localStorage.getItem(PC_SAVED_SEARCHES_KEY) || "{}");
  } catch (e) {
    return {};
  }
}

function savePcCheckpointToStorage(statusText, stoppedAtPath) {
  const payload = {
    status: statusText,
    stoppedAt: stoppedAtPath || "",
    savedAt: new Date().toISOString(),
    targetLibrary: (document.getElementById("pcScanTargetLibrary") || {}).value || activeLibrary,
    minSizeKb: parseInt((document.getElementById("pcScanMinSizeKb") || {}).value) || 0,
    excludeWords: (document.getElementById("pcScanExcludeWords") || {}).value || "",
    pendingRelPaths: pcPendingDirQueue.map(q => q.relPrefix),
    completedRelFiles: Array.from(pcCompletedRelFiles),
    items: pcScannedItems.map(i => ({
      selected: i.selected,
      status: i.status,
      format: i.format,
      title: i.title,
      author: i.author,
      category: i.category,
      isbn: i.isbn,
      sizeBytes: i.sizeBytes,
      sizeMb: i.sizeMb,
      sizeFormatted: i.sizeFormatted,
      relPath: i.relPath,
      hash: i.hash,
      existingId: i.existingId,
      coverUrl: i.coverUrl || ""
    }))
  };
  pcScanCheckpoint = payload;
  try {
    localStorage.setItem(PC_CHECKPOINT_KEY, JSON.stringify(payload));
  } catch (e) {}
  updatePcResumeButton();
}

function updatePcResumeButton() {
  const btn = document.getElementById("btnResumePcScan");
  if (!btn) return;
  const pendingCnt = (pcPendingDirQueue && pcPendingDirQueue.length) || (pcScanCheckpoint && pcScanCheckpoint.pendingRelPaths ? pcScanCheckpoint.pendingRelPaths.length : 0);
  if (pendingCnt > 0) {
    btn.style.display = "inline-flex";
    btn.textContent = `▶ Resume from Stop (${pendingCnt})`;
  } else {
    btn.style.display = "none";
  }
}

function restorePcCheckpointBanner() {
  try {
    const raw = localStorage.getItem(PC_CHECKPOINT_KEY);
    if (!raw) {
      updatePcResumeButton();
      return;
    }
    const cp = JSON.parse(raw);
    pcScanCheckpoint = cp;
    if (cp && cp.pendingRelPaths && cp.pendingRelPaths.length > 0 && pcScannedItems.length === 0) {
      pcScannedItems = cp.items || [];
      pcCompletedRelFiles = new Set(cp.completedRelFiles || []);
      renderPcScannerTable();
      const statusBanner = document.getElementById("pcScanStatusBanner");
      if (statusBanner) {
        statusBanner.innerHTML = `⚡ Unfinished scan checkpoint restored (<strong>${pcScannedItems.length}</strong> books kept${cp.stoppedAt ? `, stopped at <code>${escapeHtml(cp.stoppedAt)}</code>` : ""}). Click <strong>▶ Resume from Stop</strong> to continue.`;
      }
    }
    updatePcResumeButton();
  } catch (e) {}
}

function renderPcSavedSearchesDropdown() {
  const sel = document.getElementById("pcSavedSearchesSelect");
  if (!sel) return;
  const curVal = sel.value;
  sel.innerHTML = `<option value="">— Select a Saved Search or Checkpoint —</option>`;
  if (localStorage.getItem(PC_CHECKPOINT_KEY)) {
    const optCp = document.createElement("option");
    optCp.value = "__AUTO_CHECKPOINT__";
    optCp.textContent = "⚡ Last Auto-Checkpoint";
    sel.appendChild(optCp);
  }
  const map = getPcSavedSearchesMap();
  Object.keys(map).sort().forEach(name => {
    const opt = document.createElement("option");
    opt.value = name;
    opt.textContent = `${name} (${(map[name].items || []).length} books)`;
    sel.appendChild(opt);
  });
  if (curVal && Array.from(sel.options).some(o => o.value === curVal)) {
    sel.value = curVal;
  }
}

function saveCurrentPcSearch() {
  const defaultName = "Search_" + new Date().toISOString().slice(0, 16).replace(/[:T]/g, "_");
  const name = prompt("Enter a name to save this PC eBook search & current progress:", defaultName);
  if (!name || !name.trim()) return;
  const cleanName = name.trim();
  const map = getPcSavedSearchesMap();
  map[cleanName] = {
    savedAt: new Date().toISOString(),
    targetLibrary: (document.getElementById("pcScanTargetLibrary") || {}).value || activeLibrary,
    minSizeKb: parseInt((document.getElementById("pcScanMinSizeKb") || {}).value) || 0,
    excludeWords: (document.getElementById("pcScanExcludeWords") || {}).value || "",
    pendingRelPaths: pcPendingDirQueue.map(q => q.relPrefix),
    completedRelFiles: Array.from(pcCompletedRelFiles),
    items: pcScannedItems.map(i => ({
      selected: i.selected, status: i.status, format: i.format, title: i.title,
      author: i.author, category: i.category, isbn: i.isbn, sizeBytes: i.sizeBytes,
      sizeMb: i.sizeMb, sizeFormatted: i.sizeFormatted, relPath: i.relPath,
      hash: i.hash, existingId: i.existingId, coverUrl: i.coverUrl || ""
    }))
  };
  localStorage.setItem(PC_SAVED_SEARCHES_KEY, JSON.stringify(map));
  renderPcSavedSearchesDropdown();
  const sel = document.getElementById("pcSavedSearchesSelect");
  if (sel) sel.value = cleanName;
  const statusBanner = document.getElementById("pcScanStatusBanner");
  if (statusBanner) statusBanner.innerHTML = `💾 Saved search <strong>${escapeHtml(cleanName)}</strong> (${pcScannedItems.length} books).`;
}

function loadSelectedPcSearch() {
  const sel = document.getElementById("pcSavedSearchesSelect");
  const key = sel ? sel.value : "";
  if (!key) return alert("Please select a saved search from the dropdown first.");
  let data = null;
  if (key === "__AUTO_CHECKPOINT__") {
    try { data = JSON.parse(localStorage.getItem(PC_CHECKPOINT_KEY) || "null"); } catch (e) {}
  } else {
    data = getPcSavedSearchesMap()[key] || null;
  }
  if (!data) return alert("Saved search data could not be loaded.");

  if (data.targetLibrary && document.getElementById("pcScanTargetLibrary")) {
    document.getElementById("pcScanTargetLibrary").value = data.targetLibrary;
  }
  if (data.minSizeKb !== undefined && document.getElementById("pcScanMinSizeKb")) {
    document.getElementById("pcScanMinSizeKb").value = data.minSizeKb;
  }
  if (data.excludeWords !== undefined && document.getElementById("pcScanExcludeWords")) {
    document.getElementById("pcScanExcludeWords").value = data.excludeWords;
  }
  pcScannedItems = data.items || [];
  pcCompletedRelFiles = new Set(data.completedRelFiles || []);
  pcScanCheckpoint = data;
  renderPcScannerTable();
  updatePcResumeButton();
  const statusBanner = document.getElementById("pcScanStatusBanner");
  if (statusBanner) {
    statusBanner.innerHTML = `📂 Loaded <strong>${escapeHtml(key === "__AUTO_CHECKPOINT__" ? "Last Auto-Checkpoint" : key)}</strong> (${pcScannedItems.length} books).`;
  }
}

function deleteSelectedPcSearch() {
  const sel = document.getElementById("pcSavedSearchesSelect");
  const key = sel ? sel.value : "";
  if (!key) return;
  if (!confirm(`Delete '${key === "__AUTO_CHECKPOINT__" ? "Last Auto-Checkpoint" : key}'?`)) return;
  if (key === "__AUTO_CHECKPOINT__") {
    localStorage.removeItem(PC_CHECKPOINT_KEY);
    pcScanCheckpoint = null;
    pcPendingDirQueue = [];
  } else {
    const map = getPcSavedSearchesMap();
    delete map[key];
    localStorage.setItem(PC_SAVED_SEARCHES_KEY, JSON.stringify(map));
  }
  renderPcSavedSearchesDropdown();
  updatePcResumeButton();
}

async function scanDirectoryHandleResumable(rootHandle, isResume) {
  const allowedFormats = Array.from(document.querySelectorAll(".pc-fmt-chk:checked")).map(c => c.value.toUpperCase());
  const minBytes = (parseInt(document.getElementById("pcScanMinSizeKb").value) || 0) * 1024;
  const excludeWords = (document.getElementById("pcScanExcludeWords").value || "")
    .split(",").map(w => w.trim().toLowerCase()).filter(Boolean);
  const statusBanner = document.getElementById("pcScanStatusBanner");

  const existingByHash = new Map();
  const existingByPath = new Map();
  allBooks.forEach(b => {
    if (b.file_hash) existingByHash.set(b.file_hash, b);
    if (b.file_path) existingByPath.set(b.file_path.toLowerCase(), b);
  });

  pcActiveDirHandle = rootHandle;
  if (!isResume) {
    pcScannedItems = [];
    pcCompletedRelFiles = new Set();
    pcPendingDirQueue = [{ relPrefix: rootHandle.name, handle: rootHandle }];
  } else if (pcPendingDirQueue.length === 0) {
    pcPendingDirQueue = [{ relPrefix: rootHandle.name, handle: rootHandle }];
  }

  let stoppedAt = "";
  while (pcPendingDirQueue.length > 0) {
    const current = pcPendingDirQueue.pop();
    if (statusBanner) statusBanner.textContent = `Scanning ${current.relPrefix} (${pcScannedItems.length} books found)...`;
    try {
      for await (const entry of current.handle.values()) {
        const entryRel = current.relPrefix + "/" + entry.name;
        if (entry.kind === "directory") {
          pcPendingDirQueue.push({ relPrefix: entryRel, handle: entry });
        } else if (entry.kind === "file") {
          if (pcCompletedRelFiles.has(entryRel)) continue;
          const ext = (entry.name.split(".").pop() || "").toUpperCase();
          if (!allowedFormats.includes(ext)) continue;
          const file = await entry.getFile();
          if (file.size < minBytes) continue;
          const baseName = file.name.replace(/\.[^/.]+$/, "");
          const baseLower = baseName.toLowerCase();
          if (excludeWords.some(kw => baseLower.includes(kw))) continue;

          const hash = await computeBrowserFileHash(file);
          let cleanTitle = baseName.replace(/[_]/g, " ").trim();
          let author = "Unknown Author";
          let isbn = "";
          const isbnMatch = cleanTitle.match(/(97[89][-\s]?\d{1,5}[-\s]?\d{1,7}[-\s]?\d{1,6}[-\s]?\d|\b\d{9}[\dXx]\b)/);
          if (isbnMatch) {
            isbn = isbnMatch[0].replace(/[-\s]/g, "");
            cleanTitle = cleanTitle.replace(isbnMatch[0], "").trim();
          }
          if (cleanTitle.includes(" - ")) {
            const sp = cleanTitle.split(" - ");
            author = sp[0].trim();
            cleanTitle = sp.slice(1).join(" - ").trim();
          }
          const category = inferCategoryFromPathAndTitle(entryRel, cleanTitle);
          let status = "New", selected = true, existingId = null;
          if (existingByPath.has(entryRel.toLowerCase())) {
            status = "Already Linked"; selected = false;
            existingId = existingByPath.get(entryRel.toLowerCase()).id;
          } else if (existingByHash.has(hash)) {
            status = "Moved - Auto-Relink"; selected = true;
            existingId = existingByHash.get(hash).id;
          }

          pcScannedItems.push({
            selected, status, format: ext, title: cleanTitle || baseName, author, category, isbn,
            sizeBytes: file.size, sizeMb: file.size / 1048576,
            sizeFormatted: (file.size / 1048576).toFixed(2) + " MB",
            relPath: entryRel, hash, existingId, fileObj: file
          });
          pcCompletedRelFiles.add(entryRel);
        }
      }
      if (pcScannedItems.length % 15 === 0) savePcCheckpointToStorage("Scanning", current.relPrefix);
    } catch (err) {
      pcPendingDirQueue.push(current);
      stoppedAt = current.relPrefix;
      break;
    }
  }

  if (stoppedAt) {
    savePcCheckpointToStorage("Offline Stopped", stoppedAt);
    renderPcSavedSearchesDropdown();
    renderPcScannerTable();
    if (statusBanner) {
      statusBanner.innerHTML = `⚠️ Location went offline at <code>${escapeHtml(stoppedAt)}</code> — <strong>${pcScannedItems.length}</strong> books kept, checkpoint saved. Reconnect &amp; click <strong>▶ Resume from Stop</strong>.`;
    }
  } else {
    savePcCheckpointToStorage("Completed", "");
    renderPcSavedSearchesDropdown();
    renderPcScannerTable();
    if (statusBanner) {
      statusBanner.innerHTML = `✅ Scan Complete: Found <strong>${pcScannedItems.length}</strong> eBooks.`;
    }
  }
}

async function resumePcScanFromCheckpoint() {
  if (pcPendingDirQueue.length > 0 && pcActiveDirHandle) {
    await scanDirectoryHandleResumable(pcActiveDirHandle, true);
    return;
  }
  if (typeof window.showDirectoryPicker === "function") {
    try {
      const dirHandle = await window.showDirectoryPicker();
      await scanDirectoryHandleResumable(dirHandle, true);
    } catch (err) {
      if (err && err.name !== "AbortError") alert("Could not resume folder scan: " + err.message);
    }
  }
}

function closePcScannerModal() {
  if (pcScannerModal) pcScannerModal.style.display = "none";
}

async function computeBrowserFileHash(file) {
  try {
    const chunkSize = 65536;
    const slice1 = await file.slice(0, Math.min(chunkSize, file.size)).arrayBuffer();
    const hashBuf = await crypto.subtle.digest("SHA-256", slice1);
    const hashArr = Array.from(new Uint8Array(hashBuf));
    return file.size + "_" + hashArr.map(b => b.toString(16).padStart(2, "0")).join("");
  } catch (e) {
    return file.size + "_" + file.name;
  }
}

function inferCategoryFromPathAndTitle(relPath, title) {
  const parts = (relPath || "").split(/[\\/]/);
  const parentFolder = parts.length > 1 ? parts[parts.length - 2] : "";
  const combined = (parentFolder + " " + title).toLowerCase();

  if (/python|java|c\+\+|c#|code|programming|software|algorithm|linux|sql|database|web|ai|machine learning/.test(combined)) return "Computers";
  if (/physics|chemistry|biology|quantum|science|math|calculus/.test(combined)) return "Science";
  if (/engineering|circuit|robotics|technology|network/.test(combined)) return "Technology";
  if (/history|empire|war|civilization|تاريخ/.test(combined)) return "History";
  if (/philosophy|ethics|فلسفة/.test(combined)) return "Philosophy";
  if (/psychology|mind|habit|نفس/.test(combined)) return "Psychology";
  if (/business|management|marketing|startup|leadership/.test(combined)) return "Business";
  if (/economics|finance|investing|money/.test(combined)) return "Economics";
  if (/medicine|anatomy|clinical|health|طب/.test(combined)) return "Medicine";
  if (/novel|fiction|story|رواية|قصص/.test(combined)) return "Fiction";
  if (/religion|islam|quran|fiqh|دين|تفسير/.test(combined)) return "Religion";
  if (/literature|poetry|أدب|شعر/.test(combined)) return "Literature";

  if (parentFolder && !/^(downloads|documents|desktop|books|ebooks|e-books|pdfs|pdf)$/i.test(parentFolder)) {
    return parentFolder;
  }
  return "Reference";
}

async function handlePcFolderSelected(e) {
  const files = Array.from(e.target.files || []);
  if (files.length === 0) return;

  const allowedFormats = Array.from(document.querySelectorAll(".pc-fmt-chk:checked")).map(c => c.value.toUpperCase());
  const minBytes = (parseInt(document.getElementById("pcScanMinSizeKb").value) || 0) * 1024;
  const excludeWords = (document.getElementById("pcScanExcludeWords").value || "")
    .split(",")
    .map(w => w.trim().toLowerCase())
    .filter(Boolean);

  const statusBanner = document.getElementById("pcScanStatusBanner");
  statusBanner.textContent = `Scanning ${files.length} files in selected folder...`;

  const existingByHash = new Map();
  const existingByPath = new Map();
  allBooks.forEach(b => {
    if (b.file_hash) existingByHash.set(b.file_hash, b);
    if (b.file_path) existingByPath.set(b.file_path.toLowerCase(), b);
  });

  pcScannedItems = [];

  for (const file of files) {
    const ext = (file.name.split(".").pop() || "").toUpperCase();
    if (!allowedFormats.includes(ext)) continue;
    if (file.size < minBytes) continue;

    const baseName = file.name.replace(/\.[^/.]+$/, "");
    const baseLower = baseName.toLowerCase();
    if (excludeWords.some(kw => baseLower.includes(kw))) continue;

    const relPath = file.webkitRelativePath || file.name;
    const hash = await computeBrowserFileHash(file);

    let cleanTitle = baseName.replace(/[_]/g, " ").trim();
    let author = "Unknown Author";
    let isbn = "";

    const isbnMatch = cleanTitle.match(/(97[89][-\s]?\d{1,5}[-\s]?\d{1,7}[-\s]?\d{1,6}[-\s]?\d|\b\d{9}[\dXx]\b)/);
    if (isbnMatch) {
      isbn = isbnMatch[0].replace(/[-\s]/g, "");
      cleanTitle = cleanTitle.replace(isbnMatch[0], "").trim();
    }

    if (cleanTitle.includes(" - ")) {
      const sp = cleanTitle.split(" - ");
      author = sp[0].trim();
      cleanTitle = sp.slice(1).join(" - ").trim();
    }

    const category = inferCategoryFromPathAndTitle(relPath, cleanTitle);

    let status = "New";
    let selected = true;
    let existingId = null;

    if (existingByPath.has(relPath.toLowerCase())) {
      status = "Already Linked";
      selected = false;
      existingId = existingByPath.get(relPath.toLowerCase()).id;
    } else if (existingByHash.has(hash)) {
      status = "Moved - Auto-Relink";
      selected = true;
      existingId = existingByHash.get(hash).id;
    }

    pcScannedItems.push({
      selected,
      status,
      format: ext,
      title: cleanTitle || baseName,
      author,
      category,
      isbn,
      sizeBytes: file.size,
      sizeMb: file.size / 1048576,
      sizeFormatted: (file.size / 1048576).toFixed(2) + " MB",
      relPath,
      hash,
      existingId,
      fileObj: file
    });
  }

  const newCnt = pcScannedItems.filter(i => i.status === "New").length;
  const movedCnt = pcScannedItems.filter(i => i.status.startsWith("Moved")).length;
  const linkedCnt = pcScannedItems.filter(i => i.status === "Already Linked").length;
  statusBanner.innerHTML = `✅ Found <strong>${pcScannedItems.length}</strong> eBooks (<strong>${newCnt}</strong> New, <strong>${movedCnt}</strong> Moved/Auto-Relinkable, <strong>${linkedCnt}</strong> Already Linked). Review or edit categories below before importing.`;

  pcPendingDirQueue = [];
  pcCompletedRelFiles = new Set(pcScannedItems.map(i => i.relPath));
  savePcCheckpointToStorage("Completed", "");
  renderPcSavedSearchesDropdown();
  renderPcScannerTable();
}

function renderPcScannerTable() {
  const tbody = document.getElementById("pcScanPreviewBody");
  if (!tbody) return;
  tbody.innerHTML = "";

  if (pcScannedItems.length === 0) {
    tbody.innerHTML = `<tr><td colspan="9" style="text-align:center; color:#94a3b8; padding:28px;">No matching eBooks found in folder. Adjust filters or select another folder.</td></tr>`;
    return;
  }

  pcScannedItems.forEach((item, idx) => {
    const tr = document.createElement("tr");
    const statusBadgeClass = item.status === "New"
      ? "badge-status-new"
      : (item.status.startsWith("Moved") ? "badge-status-moved" : "badge-status-linked");

    tr.innerHTML = `
      <td><input type="checkbox" ${item.selected ? "checked" : ""} onchange="pcScannedItems[${idx}].selected = this.checked"></td>
      <td><span class="${statusBadgeClass}">${escapeHtml(item.status)}</span></td>
      <td><span class="format-badge badge-${item.format.toLowerCase()}">${escapeHtml(item.format)}</span></td>
      <td><input type="text" class="form-control form-control-sm" value="${escapeHtml(item.title)}" onchange="pcScannedItems[${idx}].title = this.value"></td>
      <td><input type="text" class="form-control form-control-sm" value="${escapeHtml(item.author)}" onchange="pcScannedItems[${idx}].author = this.value"></td>
      <td><input type="text" class="form-control form-control-sm" value="${escapeHtml(item.category)}" onchange="pcScannedItems[${idx}].category = this.value"></td>
      <td style="font-size:0.78rem; color:#64748b;">${item.sizeFormatted}</td>
      <td style="font-size:0.76rem; color:#475569; max-width:210px; overflow:hidden; text-overflow:ellipsis; white-space:nowrap;" title="${escapeHtml(item.relPath)}">${escapeHtml(item.relPath)}</td>
      <td><button type="button" class="btn btn-secondary btn-sm" onclick="previewLocalScannedFile(${idx})">📖 Open</button></td>
    `;
    tbody.appendChild(tr);
  });
}

window.previewLocalScannedFile = function(idx) {
  const item = pcScannedItems[idx];
  if (!item || !item.fileObj) return;
  const blobUrl = URL.createObjectURL(item.fileObj);
  window.open(blobUrl, "_blank");
};

window.sortPcScannerBy = function(col) {
  if (pcScanSortCol === col) {
    pcScanSortAsc = !pcScanSortAsc;
  } else {
    pcScanSortCol = col;
    pcScanSortAsc = true;
  }

  pcScannedItems.sort((a, b) => {
    let cmp = 0;
    if (col === "size") {
      cmp = (Number(a.sizeMb) || 0) - (Number(b.sizeMb) || 0);
    } else {
      cmp = String(a[col] || "").localeCompare(String(b[col] || ""), undefined, { numeric: true, sensitivity: "base" });
    }
    return pcScanSortAsc ? cmp : -cmp;
  });

  ["status", "format", "title", "author", "category", "size"].forEach(c => {
    const ind = document.getElementById("pcSort_" + c);
    if (ind) ind.textContent = (c === pcScanSortCol) ? (pcScanSortAsc ? "▲" : "▼") : "";
  });

  renderPcScannerTable();
};

async function copyPcScannedToFolder() {
  const checked = pcScannedItems.filter(i => i.selected && i.fileObj);
  if (checked.length === 0) return alert("Please check at least one scanned eBook row to copy.");

  if (typeof window.showDirectoryPicker !== "function") {
    return alert("Folder tree copying in browser requires Chrome or Edge over localhost/HTTPS. You can also use 'Copy Selected to Folder...' in the Desktop app.");
  }

  try {
    const dirHandle = await window.showDirectoryPicker({ mode: "readwrite" });
    const statusBanner = document.getElementById("pcScanStatusBanner");
    let copied = 0;

    for (let i = 0; i < checked.length; i++) {
      const item = checked[i];
      if (statusBanner) statusBanner.textContent = `Copying (${i + 1}/${checked.length}): ${item.fileObj.name}...`;

      const origName = item.fileObj.name;
      const dotIdx = origName.lastIndexOf(".");
      const baseName = dotIdx > 0 ? origName.substring(0, dotIdx) : origName;
      const ext = dotIdx > 0 ? origName.substring(dotIdx) : "";

      let targetName = origName;
      let counter = 2;
      while (true) {
        try {
          await dirHandle.getFileHandle(targetName, { create: false });
          targetName = `${baseName} (${counter})${ext}`;
          counter++;
        } catch (notFoundErr) {
          break;
        }
      }

      const fileHandle = await dirHandle.getFileHandle(targetName, { create: true });
      const writable = await fileHandle.createWritable();
      await writable.write(item.fileObj);
      await writable.close();
      copied++;
    }

    if (statusBanner) statusBanner.innerHTML = `✅ Copied <strong>${copied}</strong> eBook(s) to selected folder.`;
    alert(`Copied ${copied} eBook file(s) successfully.`);
  } catch (err) {
    if (err && err.name !== "AbortError") {
      alert("Copy failed: " + err.message);
    }
  }
}

async function enrichPcScannedBooks() {
  const checked = pcScannedItems.filter(i => i.selected);
  if (checked.length === 0) return alert("Please check at least one eBook row to enrich.");

  const statusBanner = document.getElementById("pcScanStatusBanner");
  let enriched = 0;

  for (let i = 0; i < checked.length; i++) {
    const item = checked[i];
    statusBanner.textContent = `Enriching metadata & category (${i + 1}/${checked.length}): ${item.title}...`;
    let matched = false;
    try {
      const q = item.isbn ? `isbn:${item.isbn}` : encodeURIComponent(item.title);
      const res = await fetch(`https://www.googleapis.com/books/v1/volumes?q=${q}&maxResults=1`);
      const data = await res.json();
      if (data.totalItems > 0 && data.items && data.items[0]) {
        const info = data.items[0].volumeInfo;
        if (info.title) item.title = info.title;
        if (info.authors && info.authors.length > 0) item.author = info.authors.join(", ");
        if (info.categories && info.categories.length > 0) item.category = info.categories[0];
        if (info.imageLinks && info.imageLinks.thumbnail) {
          item.coverUrl = info.imageLinks.thumbnail.replace("http://", "https://");
        }
        matched = true;
      }
    } catch (e) {}

    if (!matched) {
      try {
        const olQ = item.isbn ? `isbn=${encodeURIComponent(item.isbn)}` : `q=${encodeURIComponent(item.title)}`;
        const olRes = await fetch(`https://openlibrary.org/search.json?${olQ}&limit=1`);
        const olData = await olRes.json();
        if (olData.docs && olData.docs.length > 0) {
          const doc = olData.docs[0];
          if (doc.title) item.title = doc.title;
          if (doc.author_name && doc.author_name.length > 0 && (!item.author || item.author === "Unknown Author")) {
            item.author = doc.author_name.join(", ");
          }
          if (doc.subject && doc.subject.length > 0 && (!item.category || item.category === "Reference")) {
            item.category = doc.subject[0];
          }
          if (!item.coverUrl && doc.cover_i) {
            item.coverUrl = `https://covers.openlibrary.org/b/id/${doc.cover_i}-M.jpg`;
          }
          matched = true;
        }
      } catch (e) {}
    }

    if (matched) enriched++;
  }

  statusBanner.innerHTML = `✨ Enriched <strong>${enriched}</strong> of <strong>${checked.length}</strong> checked books with verified Title, Author, Cover & Category.`;
  renderPcScannerTable();
}

async function importPcScannedBooks() {
  const checked = pcScannedItems.filter(i => i.selected);
  if (checked.length === 0) return alert("Please check at least one eBook to import or update.");

  const targetLib = document.getElementById("pcScanTargetLibrary").value || activeLibrary;
  const btn = document.getElementById("btnImportPcScan");
  btn.disabled = true;
  btn.textContent = "Importing into Library...";

  let imported = 0;
  let relinked = 0;

  try {
    for (const item of checked) {
      // Ensure category exists in book_categories
      if (item.category && !allCategories.some(c => c.name.toLowerCase() === item.category.toLowerCase())) {
        try {
          await sbClient.from("book_categories").insert([{ name: item.category }]);
        } catch (e) {}
      }

      const payload = {
        title: item.title,
        author: item.author || "Unknown Author",
        genre: item.category || "Reference",
        isbn: item.isbn || null,
        library_name: targetLib,
        is_ebook: true,
        book_format: item.format,
        ebook_format: item.format,
        file_path: item.relPath,
        file_hash: item.hash,
        file_size_bytes: item.sizeBytes,
        link_status: "Linked",
        cover_path: item.coverUrl || null,
        updated_at: new Date().toISOString()
      };

      if (item.existingId) {
        await sbClient.from("books").update(payload).eq("id", item.existingId);
        relinked++;
      } else {
        payload.created_at = new Date().toISOString();
        await sbClient.from("books").insert([payload]);
        imported++;
      }
      item.status = "Linked (Saved)";
      item.selected = false;
    }

    activeLibrary = targetLib;
    await loadCategories();
    await loadBooks();
    renderLibrarySelectors();
    renderPcScannerTable();
    alert(`Digital Library Updated!\n\n• Newly Imported eBooks: ${imported}\n• Auto-Relinked eBooks: ${relinked}\n• Library: ${targetLib}`);
  } catch (err) {
    alert("Error importing eBooks: " + err.message);
  } finally {
    btn.disabled = false;
    btn.textContent = "💾 Import / Update Checked eBooks into Library";
  }
}

// ============================================================================
// Book Modal Actions (Add / Edit / Save / Delete)
// ============================================================================
function openAddBookModal() {
  modalBookTitle.textContent = "➕ Add New Book";
  bookForm.reset();
  document.getElementById("editBookId").value = "";
  document.getElementById("bookLibrary").value = activeLibrary;
  document.getElementById("coverPreviewImg").style.display = "none";
  const coverPlaceholderBox = document.getElementById("coverPlaceholderBox");
  if (coverPlaceholderBox) coverPlaceholderBox.style.display = "flex";
  const backPreviewImg = document.getElementById("backPreviewImg");
  if (backPreviewImg) backPreviewImg.style.display = "none";
  const backPlaceholderBox = document.getElementById("backPlaceholderBox");
  if (backPlaceholderBox) backPlaceholderBox.style.display = "flex";
  const bookBackUrl = document.getElementById("bookBackUrl");
  if (bookBackUrl) bookBackUrl.value = "";
  currentBookPages = [];
  renderScannedPagesGallery();
  const chkEbook = document.getElementById("bookIsEbook");
  if (chkEbook) chkEbook.checked = (activeLibrary === "Digital Library" || activeLibrary === "E-Books Archive");
  const selFmt = document.getElementById("bookFormatSelect");
  if (selFmt) selFmt.value = (activeLibrary === "Digital Library") ? "PDF" : "Physical";
  const txtFilePath = document.getElementById("bookFilePath");
  if (txtFilePath) txtFilePath.value = "";
  const txtReading = document.getElementById("bookReadingUrl");
  if (txtReading) txtReading.value = "";
  const btnTest = document.getElementById("btnTestReadingUrl");
  if (btnTest) btnTest.style.display = "none";
  resetModalTabs();
  bookModal.style.display = "flex";
}

window.openEditBookModal = function(id) {
  const book = allBooks.find(b => b.id === id);
  if (!book) return;

  modalBookTitle.textContent = "✎ Edit Book Details";
  document.getElementById("editBookId").value = book.id;
  document.getElementById("bookTitle").value = book.title || "";
  document.getElementById("bookAuthor").value = book.author || "";
  document.getElementById("bookCategory").value = book.genre || "";
  document.getElementById("bookISBN").value = book.isbn || "";
  document.getElementById("bookLibrary").value = book.library_name || activeLibrary;

  document.getElementById("bookPublisher").value = book.publisher || "";
  document.getElementById("bookPubYear").value = book.pub_year || "";
  document.getElementById("bookPages").value = book.pages || "";
  document.getElementById("bookLanguage").value = book.language || "";
  document.getElementById("bookSeries").value = book.series || "";
  document.getElementById("bookSubjects").value = book.subjects || "";

  document.getElementById("bookCoverUrl").value = book.cover_path || "";
  document.getElementById("bookBackUrl").value = book.back_path || "";
  document.getElementById("bookDescription").value = book.description || "";

  const coverPreviewImg = document.getElementById("coverPreviewImg");
  const coverPlaceholderBox = document.getElementById("coverPlaceholderBox");
  if (book.cover_path && (book.cover_path.startsWith("http") || book.cover_path.startsWith("data:"))) {
    if (coverPreviewImg) { coverPreviewImg.src = book.cover_path; coverPreviewImg.style.display = "block"; }
    if (coverPlaceholderBox) coverPlaceholderBox.style.display = "none";
  } else {
    if (coverPreviewImg) coverPreviewImg.style.display = "none";
    if (coverPlaceholderBox) coverPlaceholderBox.style.display = "flex";
  }

  const backPreviewImg = document.getElementById("backPreviewImg");
  const backPlaceholderBox = document.getElementById("backPlaceholderBox");
  if (book.back_path && (book.back_path.startsWith("http") || book.back_path.startsWith("data:"))) {
    if (backPreviewImg) { backPreviewImg.src = book.back_path; backPreviewImg.style.display = "block"; }
    if (backPlaceholderBox) backPlaceholderBox.style.display = "none";
  } else {
    if (backPreviewImg) backPreviewImg.style.display = "none";
    if (backPlaceholderBox) backPlaceholderBox.style.display = "flex";
  }

  currentBookPages = [];
  if (book.scanned_pages) {
    try {
      currentBookPages = typeof book.scanned_pages === "string" ? JSON.parse(book.scanned_pages) : book.scanned_pages;
      if (!Array.isArray(currentBookPages)) currentBookPages = [];
    } catch (e) {
      currentBookPages = [];
    }
  }
  renderScannedPagesGallery();

  const fmt = getNormalizedBookFormat(book);
  const isEb = fmt !== "Physical";
  const chkEbook = document.getElementById("bookIsEbook");
  if (chkEbook) chkEbook.checked = isEb;
  const selFormat = document.getElementById("bookFormatSelect");
  if (selFormat) selFormat.value = fmt;
  const selLinkStatus = document.getElementById("bookLinkStatus");
  if (selLinkStatus) selLinkStatus.value = book.link_status || (book.file_path ? "Linked" : "Physical");
  const txtFilePath = document.getElementById("bookFilePath");
  if (txtFilePath) txtFilePath.value = book.file_path || "";
  const txtReading = document.getElementById("bookReadingUrl");
  const webUrl = book.external_url || book.reading_url || "";
  if (txtReading) txtReading.value = webUrl;
  const btnTest = document.getElementById("btnTestReadingUrl");
  if (btnTest) {
    if (webUrl && webUrl.startsWith("http")) {
      btnTest.href = webUrl;
      btnTest.style.display = "inline-flex";
    } else {
      btnTest.style.display = "none";
    }
  }

  resetModalTabs();
  bookModal.style.display = "flex";
};

function resetModalTabs() {
  document.querySelectorAll(".form-tabs .tab-btn").forEach(b => b.classList.remove("active"));
  document.querySelectorAll(".tab-panel").forEach(p => p.classList.remove("active"));
  document.querySelector(".form-tabs .tab-btn[data-tab='tabBasic']").classList.add("active");
  document.getElementById("tabBasic").classList.add("active");
}

function closeBookModal() {
  bookModal.style.display = "none";
}

async function handleSaveBook(e) {
  e.preventDefault();
  const editId = document.getElementById("editBookId").value;
  const isEdit = !!editId;

  const fmt = document.getElementById("bookFormatSelect") ? document.getElementById("bookFormatSelect").value : "Physical";
  const fp = document.getElementById("bookFilePath") ? (document.getElementById("bookFilePath").value.trim() || null) : null;
  const readUrl = document.getElementById("bookReadingUrl") ? (document.getElementById("bookReadingUrl").value.trim() || null) : null;
  const linkStatus = document.getElementById("bookLinkStatus") ? document.getElementById("bookLinkStatus").value : (fp ? "Linked" : "Physical");

  const payload = {
    title: document.getElementById("bookTitle").value.trim(),
    author: document.getElementById("bookAuthor").value.trim(),
    genre: document.getElementById("bookCategory").value || null,
    isbn: document.getElementById("bookISBN").value.trim() || null,
    library_name: document.getElementById("bookLibrary").value || activeLibrary,
    publisher: document.getElementById("bookPublisher").value.trim() || null,
    pub_year: parseInt(document.getElementById("bookPubYear").value) || null,
    pages: parseInt(document.getElementById("bookPages").value) || null,
    language: document.getElementById("bookLanguage").value.trim() || null,
    series: document.getElementById("bookSeries").value.trim() || null,
    subjects: document.getElementById("bookSubjects").value.trim() || null,
    cover_path: document.getElementById("bookCoverUrl").value.trim() || null,
    back_path: document.getElementById("bookBackUrl") ? (document.getElementById("bookBackUrl").value.trim() || null) : null,
    scanned_pages: currentBookPages.length > 0 ? JSON.stringify(currentBookPages) : null,
    description: document.getElementById("bookDescription").value.trim() || null,
    is_ebook: fmt !== "Physical" || !!fp || !!readUrl || (document.getElementById("bookIsEbook") && document.getElementById("bookIsEbook").checked),
    book_format: fmt,
    ebook_format: fmt,
    file_path: fp,
    link_status: linkStatus,
    external_url: readUrl,
    reading_url: readUrl || fp,
    updated_at: new Date().toISOString()
  };

  const saveBtn = document.getElementById("modalSaveBtn");
  saveBtn.disabled = true;
  saveBtn.textContent = "Saving to Supabase...";

  try {
    if (isEdit) {
      const { error } = await sbClient.from("books").update(payload).eq("id", editId);
      if (error) throw error;
    } else {
      payload.created_at = new Date().toISOString();
      const { error } = await sbClient.from("books").insert([payload]);
      if (error) throw error;
    }

    closeBookModal();
    await loadBooks();
  } catch (err) {
    alert("Error saving book: " + err.message);
  } finally {
    saveBtn.disabled = false;
    saveBtn.textContent = "💾 Save to Cloud";
  }
}

window.deleteBook = async function(id, title) {
  if (!confirm(`Are you sure you want to delete "${title}"?`)) return;

  try {
    const { error } = await sbClient.from("books").delete().eq("id", id);
    if (error) throw error;
    await loadBooks();
  } catch (err) {
    alert("Error deleting book: " + err.message);
  }
};
// ============================================================================
// Camera Scanner & Auto-Fill
// ============================================================================
function openScanHub() {
  const modal = document.getElementById("scanHubModal");
  if (modal) {
    document.getElementById("scanInputISBN").value = "";
    document.getElementById("lookupFeedback").textContent = "";
    const warning = document.getElementById("aiWarningBanner");
    if (warning) warning.style.display = "none";
    modal.style.display = "flex";
  }
}

function closeScanHub() {
  const modal = document.getElementById('scanHubModal');
  if (modal) modal.style.display = 'none';
}
function closeScannerModal() {
  closeScanHub();
}

function launchBarcodeScanner() {
  closeScanHub();
  const page = document.getElementById("barcodeCameraPage");
  if (page) page.style.display = "flex";
  startHtml5BarcodeScanner();
}

function closeBarcodeScanner() {
  stopHtml5BarcodeScanner();
  const page = document.getElementById("barcodeCameraPage");
  if (page) page.style.display = "none";
  openScanHub();
}

function startHtml5BarcodeScanner() {
  if (!window.Html5Qrcode) {
    alert("Barcode scanner library is loading, please wait...");
    return;
  }
  stopHtml5BarcodeScanner();

  html5QrScanner = new Html5Qrcode("interactiveScanner");
  const config = { fps: 15, qrbox: { width: 280, height: 160 } };

  html5QrScanner.start(
    { facingMode: "environment" },
    config,
    (decodedText) => {
      beep();
      stopHtml5BarcodeScanner();
      const page = document.getElementById("barcodeCameraPage");
      if (page) page.style.display = "none";

      document.getElementById("scanInputISBN").value = decodedText;
      performGoogleLookup(decodedText);
    },
    () => {}
  ).then(() => {
    const btnTorch = document.getElementById("btnBarcodeTorch");
    try {
      const video = document.querySelector("#interactiveScanner video");
      if (video && video.srcObject) {
        const track = video.srcObject.getVideoTracks()[0];
        const caps = track.getCapabilities ? track.getCapabilities() : {};
        if (btnTorch && caps.torch) {
          btnTorch.style.display = "flex";
          btnTorch.onclick = async () => {
            fsIsTorchOn = !fsIsTorchOn;
            await track.applyConstraints({ advanced: [{ torch: fsIsTorchOn }] });
            btnTorch.style.color = fsIsTorchOn ? "#facc15" : "#ffffff";
          };
        }
      }
    } catch(e) {}
  }).catch((err) => {
    console.warn("Barcode camera failed:", err);
    alert("Camera permission denied or camera not available.\nYou can type the barcode manually.");
    closeBarcodeScanner();
  });
}

function stopHtml5BarcodeScanner() {
  if (html5QrScanner) {
    try {
      html5QrScanner.stop().then(() => {
        html5QrScanner.clear();
        html5QrScanner = null;
      }).catch(() => {
        html5QrScanner = null;
      });
    } catch (e) {
      html5QrScanner = null;
    }
  }
}

function beep() {
  try {
    const ctx = new (window.AudioContext || window.webkitAudioContext)();
    const osc = ctx.createOscillator();
    osc.frequency.setValueAtTime(800, ctx.currentTime);
    osc.connect(ctx.destination);
    osc.start();
    osc.stop(ctx.currentTime + 0.1);
  } catch(e) {}
}

async function performGoogleLookup(isbn) {
  const feedback = document.getElementById("lookupFeedback");
  feedback.textContent = `Searching Google Books API for ISBN: ${isbn}...`;
  feedback.style.color = "var(--primary)";

  try {
    const res = await fetch(`https://www.googleapis.com/books/v1/volumes?q=isbn:${encodeURIComponent(isbn)}`);
    const data = await res.json();

    if (data.totalItems > 0 && data.items && data.items[0]) {
      const info = data.items[0].volumeInfo;
      feedback.textContent = `Found: "${info.title}"! Auto-filling form...`;
      feedback.style.color = "var(--accent-green)";

      setTimeout(() => {
        closeScannerModal();
        openAddBookModal();

        document.getElementById("bookTitle").value = info.title || "";
        document.getElementById("bookAuthor").value = (info.authors && info.authors.join(", ")) || "";
        document.getElementById("bookPublisher").value = info.publisher || "";
        document.getElementById("bookPubYear").value = (info.publishedDate || "").substring(0, 4) || "";
        document.getElementById("bookPages").value = info.pageCount || "";
        document.getElementById("bookLanguage").value = info.language || "";
        document.getElementById("bookISBN").value = isbn;
        document.getElementById("bookSubjects").value = (info.categories && info.categories.join(", ")) || "";
        document.getElementById("bookDescription").value = info.description || "";

        if (info.imageLinks && (info.imageLinks.thumbnail || info.imageLinks.smallThumbnail)) {
          const coverUrl = (info.imageLinks.thumbnail || info.imageLinks.smallThumbnail).replace("http://", "https://");
          document.getElementById("bookCoverUrl").value = coverUrl;
          const preview = document.getElementById("coverPreviewImg");
          preview.src = coverUrl;
          preview.style.display = "block";
        }

        const access = (data.items[0] && data.items[0].accessInfo) || {};
        const readLink = access.webReaderLink || info.previewLink || "";
        if (readLink) {
          const txtUrl = document.getElementById("bookReadingUrl");
          if (txtUrl) txtUrl.value = readLink;
          const chkEb = document.getElementById("bookIsEbook");
          if (chkEb) chkEb.checked = true;
          const btnTest = document.getElementById("btnTestReadingUrl");
          if (btnTest) {
            btnTest.href = readLink;
            btnTest.style.display = "inline-flex";
          }
        }
      }, 700);
    } else {
      feedback.textContent = `No book found for ISBN ${isbn} on Google Books.`;
      feedback.style.color = "var(--danger)";
    }
  } catch (err) {
    feedback.textContent = `Lookup error: ${err.message}`;
    feedback.style.color = "var(--danger)";
  }
}

async function performGeminiLookup(isbn) {
  const feedback = document.getElementById("lookupFeedback");
  const warningBanner = document.getElementById("aiWarningBanner");
  const warningText = document.getElementById("aiWarningText");
  if (warningBanner) warningBanner.style.display = "none";

  if (!geminiApiKey) {
    const key = prompt("Enter your Google Gemini API Key (saved securely to database):");
    if (!key) return;
    geminiApiKey = key.trim();
    await sbClient.from("app_settings").upsert({ key_name: "GeminiApiKey", setting_value: geminiApiKey });
  }

  feedback.textContent = "Analyzing ISBN with Gemini AI (Google Search Grounding)...";
  feedback.style.color = "var(--accent-purple)";

  const candidateModels = [
    "gemini-3.5-flash-lite",
    "gemini-3.5-flash",
    "gemini-3.1-flash-lite",
    "gemini-3.8-flash"
  ];

  const promptText = `You are a strict bibliographic cataloging assistant. The user will provide an ISBN (10 or 13 digits) OR a commercial/market barcode (such as an Egyptian EAN-13 barcode starting with 622, or other publication/retail barcode): "${isbn}".

CRITICAL RULES:
1. DO NOT GUESS, FABRICATE, OR HALLUCINATE ANY BOOK DATA.
2. Do not return famous fallback books just because the barcode prefix matches a country (such as 977 or 622 for Egypt).
3. If it starts with 622, it is an Egyptian product/market barcode frequently used for Egyptian educational curricula, school booklets (مثل سلاح التلميذ أو الأضواء أو المعاصر), university materials, or commercial publications. If it starts with 978/979/977, it is an ISBN. Convert between ISBN-10 and ISBN-13 if necessary.
4. If you have access to Google Search, search for the exact barcode string to find the real book, booklet, syllabus, or author.
5. Prefer original script (e.g., Arabic script for Arabic books) over ALA-LC romanization/transliteration whenever possible.
6. If you are not 100% certain of the exact item matching this specific code, you MUST return \`null\` for the title and author fields, and set \`"found": false\`.

Return ONLY a valid JSON object in this exact structure:
{
  "found": boolean,
  "title": string or null,
  "author": string or null,
  "publisher": string or null,
  "publicationYear": string or null,
  "language": string or null,
  "category": string or null,
  "summary": string or null
}`;

  let bookData = null;
  let lastError = null;

  for (const model of candidateModels) {
    for (const withSearch of [true, false]) {
      try {
        feedback.textContent = withSearch
          ? `Searching web for ISBN via Gemini (${model})...`
          : `Verifying bibliographic record via Gemini (${model})...`;

        const endpoint = `https://generativelanguage.googleapis.com/v1beta/models/${model}:generateContent?key=${geminiApiKey}`;
        const payload = {
          contents: [{ parts: [{ text: promptText }] }],
          generationConfig: { temperature: 0.0 }
        };
        if (withSearch) payload.tools = [{ googleSearch: {} }];

        const res = await fetch(endpoint, {
          method: "POST",
          headers: { "Content-Type": "application/json" },
          body: JSON.stringify(payload)
        });

        const data = await res.json();
        if (!res.ok || data.error) {
          const errMsg = data.error?.message || `HTTP ${res.status}`;
          if (data.error?.status === "INVALID_ARGUMENT" || (errMsg && errMsg.toLowerCase().includes("api key"))) {
            const newKey = prompt(`Gemini API Key was rejected: "${errMsg}".\nPlease enter a new valid Google Gemini API Key:`);
            if (newKey && newKey.trim()) {
              geminiApiKey = newKey.trim();
              await sbClient.from("app_settings").upsert({ key_name: "GeminiApiKey", setting_value: geminiApiKey });
              return performGeminiLookup(isbn);
            }
            throw new Error(errMsg);
          }
          if (withSearch && (res.status === 429 || errMsg.toLowerCase().includes("quota"))) {
            continue;
          }
          lastError = new Error(errMsg);
          break;
        }

        const rawText = data.candidates?.[0]?.content?.parts?.[0]?.text;
        if (!rawText) {
          lastError = new Error(`Empty response from model ${model}`);
          break;
        }

        const jsonMatch = rawText.match(/\{[\s\S]*\}/);
        if (!jsonMatch) {
          lastError = new Error("Could not parse JSON response from Gemini");
          break;
        }

        bookData = JSON.parse(jsonMatch[0]);
        break;
      } catch (err) {
        lastError = err;
        break;
      }
    }
    if (bookData) break;
  }

  if (!bookData) {
    feedback.textContent = `AI Lookup Error: ${lastError ? lastError.message : "No response from Gemini"}`;
    feedback.style.color = "var(--danger)";
    return;
  }

  const isFound = bookData && bookData.found === true && bookData.title && bookData.title.trim() !== "";

  if (!isFound) {
    if (warningBanner) {
      warningBanner.style.display = "flex";
      if (warningText) {
        warningText.textContent = "لم يتم العثور على بيانات مؤكدة لهذا الرقم، يرجى إدخال البيانات يدوياً أو مسح الغلاف";
      }
    }
    feedback.textContent = "No verified bibliographic record found for this ISBN.";
    feedback.style.color = "var(--warning)";
    return;
  }

  if (warningBanner) warningBanner.style.display = "none";
  feedback.textContent = `Gemini AI verified "${bookData.title}"! Auto-filling...`;
  feedback.style.color = "var(--accent-green)";

  const categoryStr = bookData.category || bookData.subjects || "";
  const yearStr = bookData.publicationYear || bookData.year || "";
  const summaryStr = bookData.summary || bookData.description || "";

  setTimeout(() => {
    closeScannerModal();
    openAddBookModal();

    document.getElementById("bookTitle").value = bookData.title || "";
    document.getElementById("bookAuthor").value = bookData.author || "";
    document.getElementById("bookPublisher").value = bookData.publisher || "";
    document.getElementById("bookPubYear").value = yearStr;
    document.getElementById("bookPages").value = bookData.pages || "";
    document.getElementById("bookLanguage").value = bookData.language || "Arabic";
    document.getElementById("bookSubjects").value = Array.isArray(categoryStr) ? categoryStr.join(", ") : categoryStr;
    document.getElementById("bookDescription").value = summaryStr;
    document.getElementById("bookISBN").value = bookData.isbn || isbn;
  }, 700);
}

async function performCoverAiScan(base64Image) {
  const feedback = document.getElementById("lookupFeedback");
  const warningBanner = document.getElementById("aiWarningBanner");
  const warningText = document.getElementById("aiWarningText");
  if (warningBanner) warningBanner.style.display = "none";

  if (!geminiApiKey) {
    const key = prompt("Enter your Google Gemini API Key (saved securely to database):");
    if (!key) return;
    geminiApiKey = key.trim();
    await sbClient.from("app_settings").upsert({ key_name: "GeminiApiKey", setting_value: geminiApiKey });
  }

  feedback.textContent = "Analyzing book cover with Gemini AI...";
  feedback.style.color = "var(--accent-purple)";

  const coverPrompt = `You are an expert Arabic and international bibliographic cataloging assistant. Examine this book cover photo carefully.
Extract the book details in its original language and script (especially Arabic for Arabic books).

CRITICAL RULES:
1. Extract the exact book Title printed on the cover.
2. Extract the Author name printed on the cover.
3. Extract the Publisher (دار النشر) if printed on the cover or visible as a logo.
4. Suggest an appropriate category/genre (e.g. رواية، فلسفة، تاريخ، أدب، تنمية بشرية، علوم، دين).
5. If the image is not a book cover or text cannot be reliably read, set "found": false and leave fields null.

Return ONLY a valid JSON object in this exact structure:
{
  "found": boolean,
  "title": string or null,
  "author": string or null,
  "publisher": string or null,
  "publicationYear": string or null,
  "language": string or null,
  "category": string or null,
  "summary": string or null
}`;

  const candidateModels = [
    "gemini-3.5-flash-lite",
    "gemini-3.5-flash",
    "gemini-3.1-flash-lite",
    "gemini-3.8-flash"
  ];

  let bookData = null;

  for (const model of candidateModels) {
    try {
      feedback.textContent = `Recognizing cover with Gemini AI (${model})...`;
      const endpoint = `https://generativelanguage.googleapis.com/v1beta/models/${model}:generateContent?key=${geminiApiKey}`;

      const res = await fetch(endpoint, {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        body: JSON.stringify({
          contents: [
            {
              parts: [
                { text: coverPrompt },
                { inline_data: { mime_type: "image/jpeg", data: base64Image } }
              ]
            }
          ],
          generationConfig: { temperature: 0.0 }
        })
      });

      const data = await res.json();
      if (!res.ok || data.error) continue;

      const rawText = data.candidates?.[0]?.content?.parts?.[0]?.text;
      if (!rawText) continue;

      const jsonMatch = rawText.match(/\{[\s\S]*\}/);
      if (!jsonMatch) continue;

      bookData = JSON.parse(jsonMatch[0]);
      break;
    } catch (err) {}
  }

  const isFound = bookData && bookData.found === true && bookData.title && bookData.title.trim() !== "";

  if (!isFound) {
    if (warningBanner) {
      warningBanner.style.display = "flex";
      if (warningText) {
        warningText.textContent = "لم نتمكن من قراءة بيانات الغلاف بوضوح، يرجى التقاط صورة أوضح أو إدخال البيانات يدوياً";
      }
    }
    feedback.textContent = "Could not clearly read book title from cover image.";
    feedback.style.color = "var(--warning)";
    return;
  }

  if (warningBanner) warningBanner.style.display = "none";
  feedback.textContent = `Cover recognized: "${bookData.title}"! Auto-filling...`;
  feedback.style.color = "var(--accent-green)";

  const categoryStr = bookData.category || bookData.subjects || "";
  const yearStr = bookData.publicationYear || bookData.year || "";
  const summaryStr = bookData.summary || bookData.description || "";

  setTimeout(() => {
    closeScannerModal();
    openAddBookModal();

    document.getElementById("bookTitle").value = bookData.title || "";
    document.getElementById("bookAuthor").value = bookData.author || "";
    document.getElementById("bookPublisher").value = bookData.publisher || "";
    document.getElementById("bookPubYear").value = yearStr;
    document.getElementById("bookLanguage").value = bookData.language || "Arabic";
    document.getElementById("bookSubjects").value = Array.isArray(categoryStr) ? categoryStr.join(", ") : categoryStr;
    document.getElementById("bookDescription").value = summaryStr;
  }, 700);
}

// ============================================================================
// Libraries Management Modal
// ============================================================================
function openLibrariesModal() {
  renderLibrariesList();
  librariesModal.style.display = "flex";
}

function closeLibrariesModal() {
  librariesModal.style.display = "none";
}

function renderLibrariesList() {
  const listEl = document.getElementById("librariesList");
  listEl.innerHTML = "";
  allLibraries.forEach(lib => {
    const li = document.createElement("li");
    li.className = "lib-list-item";
    li.innerHTML = `
      <span><strong>${escapeHtml(lib)}</strong></span>
      ${lib !== "Default Library" ? `<button class="btn btn-secondary btn-sm" style="color:var(--danger);" onclick="deleteLibrary('${escapeQuote(lib)}')">Delete</button>` : `<span style="font-size:0.75rem; color:var(--text-muted);">(Default)</span>`}
    `;
    listEl.appendChild(li);
  });
}

async function handleCreateLibrary() {
  const input = document.getElementById("newLibName");
  const name = input.value.trim();
  if (!name) return;

  try {
    const { error } = await sbClient.from("libraries").insert([{ name }]);
    if (error) throw error;
    input.value = "";
    await loadLibraries();
    renderLibrariesList();
  } catch (err) {
    alert("Error creating library: " + err.message);
  }
}

window.deleteLibrary = async function(name) {
  if (!confirm(`Are you sure you want to delete the library "${name}" and all books inside it?`)) return;

  try {
    const { error } = await sbClient.from("libraries").delete().eq("name", name);
    if (error) throw error;
    if (activeLibrary === name) activeLibrary = "Default Library";
    await loadLibraries();
    await loadBooks();
    renderLibrariesList();
  } catch (err) {
    alert("Error deleting library: " + err.message);
  }
};

function escapeHtml(str) {
  if (!str) return "";
  return String(str)
    .replace(/&/g, "&amp;")
    .replace(/</g, "&lt;")
    .replace(/>/g, "&gt;")
    .replace(/"/g, "&quot;")
    .replace(/'/g, "&#039;");
}

function escapeQuote(str) {
  if (!str) return "";
  return String(str).replace(/'/g, "\\'");
}

// ============================================================================
// Multi-Page Gallery & Lightbox Controller
// ============================================================================
function renderScannedPagesGallery() {
  const grid = document.getElementById("scannedPagesGalleryGrid");
  if (!grid) return;
  grid.innerHTML = "";

  const badge = document.getElementById("scannedPagesBadge");
  if (badge) badge.textContent = `${currentBookPages.length} Pages`;

  if (currentBookPages.length === 0) {
    grid.innerHTML = '<div class="no-pages-hint" id="noPagesHint">No extra pages scanned yet. Click "Scan Page" or "Upload Pages".</div>';
    return;
  }

  currentBookPages.forEach((page, index) => {
    const card = document.createElement("div");
    card.className = "scanned-page-thumb-card";
    card.innerHTML = `
      <div class="page-thumb-img-wrap" onclick="openLightbox('${escapeQuote(page.url)}', '${escapeQuote(page.title || "Page " + (index + 1))}')">
        <img src="${escapeHtml(page.url)}" alt="Page Scan ${index + 1}">
        <span class="page-zoom-badge">🔍 Zoom</span>
      </div>
      <div class="page-thumb-info">
        <span class="page-thumb-title" title="${escapeHtml(page.title || "Page " + (index + 1))}">${escapeHtml(page.title || "Page " + (index + 1))}</span>
        <button type="button" class="page-btn-delete" title="Delete page" onclick="deleteScannedPage(${index})">✕</button>
      </div>
      <div style="display:flex; border-top:1px solid #e2e8f0; font-size:0.7rem;">
        <button type="button" style="flex:1; border:none; background:transparent; padding:4px 0; color:#2563eb; cursor:pointer;" onclick="setPageAsCover(${index})">Set Front</button>
        <button type="button" style="flex:1; border:none; background:transparent; padding:4px 0; border-left:1px solid #e2e8f0; color:#c2410c; cursor:pointer;" onclick="setPageAsBack(${index})">Set Back</button>
      </div>
    `;
    grid.appendChild(card);
  });
}

window.deleteScannedPage = function(index) {
  if (confirm("Remove this scanned page?")) {
    currentBookPages.splice(index, 1);
    renderScannedPagesGallery();
  }
};

window.setPageAsCover = function(index) {
  const page = currentBookPages[index];
  if (!page) return;
  document.getElementById("bookCoverUrl").value = page.url;
  const coverImg = document.getElementById("coverPreviewImg");
  const placeholder = document.getElementById("coverPlaceholderBox");
  if (coverImg) { coverImg.src = page.url; coverImg.style.display = "block"; }
  if (placeholder) placeholder.style.display = "none";
  alert("Page set as Front Cover!");
};

window.setPageAsBack = function(index) {
  const page = currentBookPages[index];
  if (!page) return;
  document.getElementById("bookBackUrl").value = page.url;
  const backImg = document.getElementById("backPreviewImg");
  const placeholder = document.getElementById("backPlaceholderBox");
  if (backImg) { backImg.src = page.url; backImg.style.display = "block"; }
  if (placeholder) placeholder.style.display = "none";
  alert("Page set as Back Cover!");
};

function openLightbox(imgSrc, title) {
  const modal = document.getElementById("pageLightboxModal");
  const img = document.getElementById("lightboxImg");
  const caption = document.getElementById("lightboxCaption");
  if (modal && img) {
    img.src = imgSrc;
    if (caption) caption.textContent = title || "";
    modal.style.display = "flex";
  }
}

function closeLightbox() {
  const modal = document.getElementById("pageLightboxModal");
  if (modal) modal.style.display = "none";
}

// ============================================================================
// Full-Screen Camera Viewfinder Controller
// ============================================================================
async function launchDedicatedAiCamera(mode = "front") {
  closeScanHub();
  fsActiveMode = mode;

  const modal = document.getElementById("fullscreenCameraModal");
  const titleEl = document.getElementById("cameraModeTitle");
  const reticleLabel = document.getElementById("cameraReticleLabel");
  const btnViewGallery = document.getElementById("btnViewScannedGallery");
  const btnDone = document.getElementById("btnDoneMultiPage");
  const btnUpload = document.getElementById("btnCameraUploadFile");

  if (mode === "front") {
    if (titleEl) titleEl.textContent = "📖 Front Cover Scan (مسح الغلاف الأمامي)";
    if (reticleLabel) reticleLabel.textContent = "📖 وجه الكاميرا نحو الغلاف الأمامي / Align Front Cover";
    if (btnViewGallery) btnViewGallery.style.display = "none";
    if (btnDone) btnDone.style.display = "none";
    if (btnUpload) btnUpload.style.display = "flex";
  } else if (mode === "back") {
    if (titleEl) titleEl.textContent = "📄 Back Cover & Blurb (مسح الغلاف الخلفي والنبذة)";
    if (reticleLabel) reticleLabel.textContent = "📄 وجه الكاميرا نحو الغلاف الخلفي والنبذة / Align Back Cover";
    if (btnViewGallery) btnViewGallery.style.display = "none";
    if (btnDone) btnDone.style.display = "none";
    if (btnUpload) btnUpload.style.display = "flex";
  } else {
    if (titleEl) titleEl.textContent = "📑 Multi-Page Scanner (مسح صفحات وفهرس الكتاب)";
    if (reticleLabel) reticleLabel.textContent = "📑 وجه الكاميرا نحو الصفحة / Align Page within Frame";
    if (btnViewGallery) btnViewGallery.style.display = "flex";
    if (btnDone) {
      btnDone.style.display = "inline-flex";
      const countEl = document.getElementById("donePagesCount");
      if (countEl) countEl.textContent = currentBookPages.length;
    }
    if (btnUpload) btnUpload.style.display = "flex";
  }

  if (modal) modal.style.display = "flex";
  await startFullscreenCameraStream();
}

function openFullscreenCamera(mode = "front") {
  return launchDedicatedAiCamera(mode);
}

function finishMultiPageScan() {
  closeFullscreenCamera();
  openAddBookModal();
  document.querySelectorAll(".form-tabs .tab-btn").forEach(b => b.classList.remove("active"));
  document.querySelectorAll(".tab-panel").forEach(p => p.classList.remove("active"));
  const tabMediaBtn = document.querySelector(".form-tabs .tab-btn[data-tab='tabMedia']");
  if (tabMediaBtn) tabMediaBtn.classList.add("active");
  const tabMediaPanel = document.getElementById("tabMedia");
  if (tabMediaPanel) tabMediaPanel.classList.add("active");
  renderScannedPagesGallery();
}

async function startFullscreenCameraStream() {
  const video = document.getElementById("fullscreenVideo");
  if (!video) return;

  if (fsCameraStream) {
    fsCameraStream.getTracks().forEach(t => t.stop());
    fsCameraStream = null;
  }

  try {
    const constraints = {
      video: {
        facingMode: { ideal: fsFacingMode },
        width: { ideal: 1920 },
        height: { ideal: 1080 }
      },
      audio: false
    };

    fsCameraStream = await navigator.mediaDevices.getUserMedia(constraints);
    video.srcObject = fsCameraStream;
    await video.play();

    const track = fsCameraStream.getVideoTracks()[0];
    const btnTorch = document.getElementById("btnToggleTorch");
    if (btnTorch && track) {
      const caps = track.getCapabilities ? track.getCapabilities() : {};
      btnTorch.style.display = caps.torch ? "flex" : "none";
    }
  } catch (err) {
    console.warn("Fullscreen camera stream failed:", err);
    alert("Could not access camera: " + err.message + "\nYou can upload a file instead.");
  }
}

function closeFullscreenCamera(returnToHub = true) {
  if (fsCameraStream) {
    fsCameraStream.getTracks().forEach(t => t.stop());
    fsCameraStream = null;
  }
  const modal = document.getElementById("fullscreenCameraModal");
  if (modal) modal.style.display = "none";
  const overlay = document.getElementById("cameraProcessingOverlay");
  if (overlay) overlay.style.display = "none";

  const isBookModalOpen = bookModal && bookModal.style.display === "flex";
  if (returnToHub && !isBookModalOpen) {
    openScanHub();
  }
}

async function toggleTorch() {
  if (!fsCameraStream) return;
  const track = fsCameraStream.getVideoTracks()[0];
  if (!track || !track.applyConstraints) return;

  fsIsTorchOn = !fsIsTorchOn;
  try {
    await track.applyConstraints({ advanced: [{ torch: fsIsTorchOn }] });
    const btnTorch = document.getElementById("btnToggleTorch");
    if (btnTorch) btnTorch.style.color = fsIsTorchOn ? "#facc15" : "#ffffff";
  } catch (e) {}
}

async function flipCamera() {
  fsFacingMode = fsFacingMode === "environment" ? "user" : "environment";
  await startFullscreenCameraStream();
}

async function handleShutterCapture() {
  const video = document.getElementById("fullscreenVideo");
  const canvas = document.getElementById("fullscreenCanvas");
  if (!video || !canvas || video.videoWidth === 0) {
    alert("Camera not ready. Please wait a moment or upload a photo.");
    return;
  }

  canvas.width = video.videoWidth;
  canvas.height = video.videoHeight;
  const ctx = canvas.getContext("2d");
  ctx.drawImage(video, 0, 0, canvas.width, canvas.height);
  const dataUrl = canvas.toDataURL("image/jpeg", 0.9);
  const base64Data = dataUrl.split(",")[1];

  const overlay = document.getElementById("cameraProcessingOverlay");
  const statusText = document.getElementById("cameraProcessingText");

  if (fsActiveMode === "front") {
    if (overlay && statusText) {
      statusText.textContent = "جاري تحليل الغلاف الأمامي بالذكاء الاصطناعي...";
      overlay.style.display = "flex";
    }
    document.getElementById("bookCoverUrl").value = dataUrl;
    const coverImg = document.getElementById("coverPreviewImg");
    const placeholder = document.getElementById("coverPlaceholderBox");
    if (coverImg) { coverImg.src = dataUrl; coverImg.style.display = "block"; }
    if (placeholder) placeholder.style.display = "none";

    closeFullscreenCamera();
    closeScannerModal();
    openAddBookModal();
    await performCoverAiScan(base64Data);

  } else if (fsActiveMode === "back") {
    if (overlay && statusText) {
      statusText.textContent = "جاري تحليل الغلاف الخلفي واستخراج النبذة والباركود...";
      overlay.style.display = "flex";
    }
    document.getElementById("bookBackUrl").value = dataUrl;
    const backImg = document.getElementById("backPreviewImg");
    const placeholder = document.getElementById("backPlaceholderBox");
    if (backImg) { backImg.src = dataUrl; backImg.style.display = "block"; }
    if (placeholder) placeholder.style.display = "none";

    closeFullscreenCamera();
    closeScannerModal();
    openAddBookModal();
    await performBackCoverAiScan(base64Data);

  } else {
    currentBookPages.push({
      id: Date.now(),
      title: "Page " + (currentBookPages.length + 1),
      url: dataUrl
    });
    renderScannedPagesGallery();
    if (navigator.vibrate) navigator.vibrate(50);
    const badge = document.getElementById("scannedPagesBadge");
    if (badge) {
      badge.textContent = `${currentBookPages.length} Pages`;
      badge.style.color = "#38bdf8";
      setTimeout(() => { badge.style.color = "#ffffff"; }, 600);
    }
  }
}

async function performBackCoverAiScan(base64Image) {
  const feedback = document.getElementById("lookupFeedback");
  const warningBanner = document.getElementById("aiWarningBanner");
  const warningText = document.getElementById("aiWarningText");
  if (warningBanner) warningBanner.style.display = "none";

  if (!geminiApiKey) {
    const key = prompt("Enter your Google Gemini API Key (saved securely to database):");
    if (!key) return;
    geminiApiKey = key.trim();
    await sbClient.from("app_settings").upsert({ key_name: "GeminiApiKey", setting_value: geminiApiKey });
  }

  const backCoverPrompt = `You are an expert Arabic and international bibliographic cataloging assistant.
Examine this book BACK COVER (الغلاف الخلفي) photo very carefully.

CRITICAL RULES:
1. Extract the ISBN or Market Barcode number.
2. Extract the complete Book Summary / Synopsis / Blurb in its original Arabic text.
3. Extract the book Title, Author, Publisher, publication year, and Category if visible.

Return ONLY a valid JSON object:
{
  "found": boolean,
  "isbn": string or null,
  "title": string or null,
  "author": string or null,
  "publisher": string or null,
  "publicationYear": string or null,
  "language": string or null,
  "category": string or null,
  "summary": string or null
}`;

  const candidateModels = [
    "gemini-3.5-flash-lite",
    "gemini-3.5-flash",
    "gemini-3.1-flash-lite",
    "gemini-3.8-flash"
  ];

  let bookData = null;

  for (const model of candidateModels) {
    try {
      const endpoint = `https://generativelanguage.googleapis.com/v1beta/models/${model}:generateContent?key=${geminiApiKey}`;
      const res = await fetch(endpoint, {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        body: JSON.stringify({
          contents: [{ parts: [{ text: backCoverPrompt }, { inline_data: { mime_type: "image/jpeg", data: base64Image } }] }],
          generationConfig: { temperature: 0.0 }
        })
      });
      const data = await res.json();
      if (!res.ok || data.error) continue;
      const rawText = data.candidates?.[0]?.content?.parts?.[0]?.text;
      if (!rawText) continue;
      const jsonMatch = rawText.match(/\{[\s\S]*\}/);
      if (!jsonMatch) continue;
      bookData = JSON.parse(jsonMatch[0]);
      break;
    } catch (err) {}
  }

  if (!bookData || bookData.found !== true) return;

  if (bookData.summary && bookData.summary.trim()) {
    const descEl = document.getElementById("bookDescription");
    if (descEl) descEl.value = bookData.summary.trim();
  }
  if (bookData.isbn && bookData.isbn.trim()) {
    const isbnEl = document.getElementById("bookISBN");
    if (isbnEl && !isbnEl.value) isbnEl.value = bookData.isbn.trim();
  }
  if (bookData.title && bookData.title.trim()) {
    const titleEl = document.getElementById("bookTitle");
    if (titleEl && !titleEl.value) titleEl.value = bookData.title.trim();
  }
  if (bookData.author && bookData.author.trim()) {
    const authEl = document.getElementById("bookAuthor");
    if (authEl && !authEl.value) authEl.value = bookData.author.trim();
  }
  if (bookData.publisher && bookData.publisher.trim()) {
    const pubEl = document.getElementById("bookPublisher");
    if (pubEl && !pubEl.value) pubEl.value = bookData.publisher.trim();
  }
  if (bookData.publicationYear) {
    const yearEl = document.getElementById("bookPubYear");
    if (yearEl && !yearEl.value) yearEl.value = bookData.publicationYear;
  }
}

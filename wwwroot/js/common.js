// Ortak Oturum (Auth), API İstekleri ve Modern Google Maps JavaScript API Yöneticisi

const LineAssistAuth = {
    getToken() {
        return localStorage.getItem('la_token');
    },
    getSession() {
        const raw = localStorage.getItem('la_session');
        if (!raw) return null;
        try { return JSON.parse(raw); } catch { return null; }
    },
    saveSession(sessionObj) {
        localStorage.setItem('la_token', sessionObj.token);
        localStorage.setItem('la_session', JSON.stringify(sessionObj));
    },
    clearSession() {
        localStorage.removeItem('la_token');
        localStorage.removeItem('la_session');
    },
    async apiFetch(url, options = {}) {
        const headers = Object.assign({ 'Content-Type': 'application/json' }, options.headers || {});
        const token = this.getToken();
        if (token) headers['X-LineAssist-Token'] = token;

        const response = await fetch(url, Object.assign({}, options, { headers }));
        let data = null;
        try { data = await response.json(); } catch { data = {}; }

        if (response.status === 401 && !url.includes('/api/auth/')) {
            this.clearSession();
            window.location.href = '/';
            throw new Error('Oturum süresi doldu.');
        }
        if (!response.ok) {
            throw new Error(data?.error || 'İşlem sırasında bir hata oluştu.');
        }
        return data;
    },
    async logoutAndRedirect() {
        try { await this.apiFetch('/api/auth/logout', { method: 'POST' }); } catch {}
        this.clearSession();
        window.location.href = '/';
    },
    getInitials(fullName) {
        if (!fullName) return 'LA';
        const parts = fullName.trim().split(/\s+/);
        if (parts.length === 1) return parts[0].substring(0, 2).toUpperCase();
        return (parts[0][0] + parts[parts.length - 1][0]).toUpperCase();
    },
    renderHeaderUserChip(avatarElemId, nameElemId, fullName, photoUrl, suffixText = '') {
        const av = document.getElementById(avatarElemId);
        const nm = document.getElementById(nameElemId);
        if (nm) nm.textContent = `${fullName || 'Kullanıcı'}${suffixText}`;
        if (av) {
            if (photoUrl) {
                av.innerHTML = `<img src="${photoUrl}" alt="${fullName || ''}" />`;
            } else {
                av.textContent = this.getInitials(fullName);
            }
        }
    }
};

function showToast(msg) {
    let container = document.getElementById('toastContainer');
    if (!container) {
        container = document.createElement('div');
        container.id = 'toastContainer';
        container.className = 'toast-container';
        document.body.appendChild(container);
    }
    const el = document.createElement('div');
    el.className = 'toast';
    el.textContent = msg;
    container.appendChild(el);
    setTimeout(() => el.remove(), 4000);
}

/**
 * Google Maps Platform Modern JS SDK Yöneticisi
 * - Dynamic Library Import (importLibrary('maps'), importLibrary('marker'), importLibrary('geocoding'), importLibrary('routes'))
 * - AdvancedMarkerElement + DEMO_MAP_ID (Zero-Legacy: google.maps.Marker KULLANILMAZ)
 * - Route.computeRoutes + createPolylines (Zero-Legacy: DirectionsService KULLANILMAZ)
 * - Usage Attribution ID: gmp_git_agentskills_v1
 */
class LineAssistGoogleMapController {
    constructor(containerId, onMapClickCallback = null) {
        this.containerId = containerId;
        this.onMapClickCallback = onMapClickCallback;
        this.map = null;
        this.geocoder = null;
        this.MapClass = null;
        this.AdvancedMarkerElement = null;
        this.RouteClass = null;
        this.LatLngBounds = null;
        this.PolylineClass = null;
        this.InfoWindowClass = null;
        this.infoWindow = null;

        this.markers = [];
        this.polylines = [];
        this.lastRouteKey = null;
        this.routeErrorLatchedKey = null;
        this.isReady = false;
    }

    async initialize() {
        const cfgResp = await fetch('/api/config/maps');
        const cfg = await cfgResp.json();

        if (!cfg.hasApiKey || !cfg.apiKey) {
            this.showMissingKeyOverlay();
            return false;
        }

        try {
            this.injectBootstrapLoader(cfg.apiKey);

            const [mapsLib, markerLib, geocodingLib, routesLib, coreLib] = await Promise.all([
                google.maps.importLibrary('maps'),
                google.maps.importLibrary('marker'),
                google.maps.importLibrary('geocoding'),
                google.maps.importLibrary('routes'),
                google.maps.importLibrary('core')
            ]);

            this.MapClass = mapsLib.Map;
            this.PolylineClass = mapsLib.Polyline;
            this.InfoWindowClass = mapsLib.InfoWindow;
            this.AdvancedMarkerElement = markerLib.AdvancedMarkerElement;
            this.geocoder = new geocodingLib.Geocoder();
            this.RouteClass = routesLib.Route;
            this.LatLngBounds = coreLib.LatLngBounds;

            const container = document.getElementById(this.containerId);
            this.map = new this.MapClass(container, {
                center: { lat: 41.0422, lng: 29.0083 }, // İstanbul merkez başlangıç kamerası
                zoom: 12,
                mapId: 'DEMO_MAP_ID',
                mapTypeControl: false,
                streetViewControl: false,
                fullscreenControl: true,
                internalUsageAttributionIds: ['gmp_git_agentskills_v1']
            });

            this.infoWindow = new this.InfoWindowClass();

            this.map.addListener('click', async (event) => {
                if (!this.onMapClickCallback || !event.latLng) return;
                const lat = Number(event.latLng.lat().toFixed(6));
                const lng = Number(event.latLng.lng().toFixed(6));
                const address = await this.reverseGeocode(lat, lng);
                this.onMapClickCallback({ lat, lng, address });
            });

            this.isReady = true;
            return true;
        } catch (err) {
            console.error('Google Maps yükleme hatası:', err);
            this.showMissingKeyOverlay(err.message);
            return false;
        }
    }

    injectBootstrapLoader(apiKey) {
        if (window.google && window.google.maps && window.google.maps.importLibrary) return;
        ((g) => {
            var h, a, k, p = "The Google Maps JavaScript API", c = "google", l = "importLibrary", q = "__ib__", m = document, b = window;
            b = b[c] || (b[c] = {});
            var d = b.maps || (b.maps = {}), r = new Set, e = new URLSearchParams,
                u = () => h || (h = new Promise(async (f, n) => {
                    await (a = m.createElement("script"));
                    e.set("libraries", [...r] + "");
                    for (k in g) e.set(k.replace(/[A-Z]/g, t => "_" + t[0].toLowerCase()), g[k]);
                    e.set("callback", c + ".maps." + q);
                    a.src = `https://maps.${c}apis.com/maps/api/js?` + e;
                    d[q] = f;
                    a.onerror = () => h = n(Error(p + " could not load."));
                    a.nonce = m.querySelector("script[nonce]")?.nonce || "";
                    m.head.append(a);
                }));
            d[l] ? console.warn(p + " only loads once.") : d[l] = (f, ...n) => r.add(f) && u().then(() => d[l](f, ...n));
        })({
            key: apiKey,
            v: "weekly",
            language: "tr",
            region: "TR"
        });
    }

    showMissingKeyOverlay(errorDetail = '') {
        const mapPane = document.getElementById(this.containerId)?.parentElement;
        if (!mapPane || document.getElementById('gmpMissingOverlay')) return;

        const overlay = document.createElement('div');
        overlay.id = 'gmpMissingOverlay';
        overlay.className = 'maps-key-overlay';
        overlay.innerHTML = `
            <div class="maps-key-card">
                <h2 style="color:#0a365a;margin-bottom:8px;">🗺️ Google Maps Hesabınızı Bağlayın</h2>
                <p style="font-size:0.86rem;color:#475569;line-height:1.5;margin-bottom:12px;">
                    Canlı Google Haritalar, Adres Çözümleme (Geocoding) ve Rota Çizimi (Routes API) özelliklerinin kendi Google hesabınız üzerinden çalışması için Google Maps API Anahtarınız gereklidir.
                </p>
                ${errorDetail ? `<div style="background:#fef2f2;color:#991b1b;padding:8px 10px;border-radius:8px;font-size:0.78rem;margin-bottom:10px;">Detay: ${errorDetail}</div>` : ''}
                <div style="background:#f8fafc;border:1px solid #e2e8f0;padding:12px;border-radius:10px;font-size:0.8rem;line-height:1.55;margin-bottom:14px;">
                    <strong>Google Hesabınızdan Hızlı Anahtar Alma:</strong><br/>
                    1. Kendi Google Cloud projeniz varsa <a href="https://console.cloud.google.com/google/maps-apis/credentials?utm_campaign=gmp_git_agentskills_v1" target="_blank" rel="noopener">Google Cloud Console Credentials</a> sayfasından API Key kopyalayın.<br/>
                    2. Kredi kartı / fatura kurmadan hemen denemek için <a href="https://mapsplatform.google.com/maps-demo-key?utm_campaign=gmp_git_agentskills_v1" target="_blank" rel="noopener">Google Maps Demo Key</a> sayfasına Google hesabınızla giriş yapıp ücretsiz anahtar üretin.<br/>
                    3. Anahtarı <strong>Site Yöneticisi (Admin) Paneli</strong> üzerinden veya <code>GOOGLE_MAPS_API_KEY</code> ortam değişkeni olarak kaydedin.
                </div>
                <a href="/admin.html" class="btn-orange" style="display:inline-block;text-decoration:none;">⚙️ Yönetici Panelinden API Key Gir</a>
            </div>
        `;
        mapPane.appendChild(overlay);
    }

    async reverseGeocode(lat, lng) {
        if (!this.isReady || !this.geocoder) {
            return `${lat.toFixed(5)}, ${lng.toFixed(5)}`;
        }
        try {
            const { results } = await this.geocoder.geocode({ location: { lat, lng } });
            if (results && results[0] && results[0].formatted_address) {
                return results[0].formatted_address;
            }
        } catch (err) {
            console.warn('Reverse geocoding uyarısı (kota/yetki):', err);
        }
        return `${lat.toFixed(5)}, ${lng.toFixed(5)}`;
    }

    getBrowserCurrentLocation() {
        return new Promise((resolve, reject) => {
            if (!navigator.geolocation) {
                reject(new Error('Tarayıcınız konum özelliğini desteklemiyor.'));
                return;
            }
            navigator.geolocation.getCurrentPosition(
                async (pos) => {
                    const lat = Number(pos.coords.latitude.toFixed(6));
                    const lng = Number(pos.coords.longitude.toFixed(6));
                    const address = await this.reverseGeocode(lat, lng);
                    if (this.isReady && this.map) {
                        this.map.panTo({ lat, lng });
                        this.map.setZoom(15);
                    }
                    resolve({ lat, lng, address });
                },
                (err) => {
                    reject(new Error('Cihaz konum izni alınamadı. Tarayıcı adres çubuğundan konum izni verin veya Haritadan Seç seçeneğini kullanın.'));
                },
                { enableHighAccuracy: true, timeout: 10000 }
            );
        });
    }

    clearOverlays() {
        this.markers.forEach(m => { m.map = null; });
        this.markers = [];
    }

    clearRoutePolylines() {
        this.polylines.forEach(p => p.setMap(null));
        this.polylines = [];
    }

    addBadgeMarker(lat, lng, badgeClass, text, popupHtml = null) {
        if (!this.isReady || !this.map) return null;

        const badge = document.createElement('div');
        badge.className = `gm-badge-marker ${badgeClass}`;
        badge.textContent = text;

        const marker = new this.AdvancedMarkerElement({
            map: this.map,
            position: { lat, lng },
            title: text
        });
        // CF7 compliance: prefer marker.append(htmlElement)
        marker.append(badge);

        if (popupHtml) {
            badge.style.cursor = 'pointer';
            badge.addEventListener('click', (e) => {
                e.stopPropagation();
                this.infoWindow.setContent(`<div style="font-family:'Plus Jakarta Sans',sans-serif;font-size:13px;line-height:1.45;color:#0f172a;">${popupHtml}</div>`);
                this.infoWindow.open({ map: this.map, anchor: marker });
            });
        }

        this.markers.push(marker);
        return marker;
    }

    /**
     * Google Maps Routes API (Route.computeRoutes) üzerinden anlık gerçek yol süresini (dakika) ve mesafesini (km) hesaplar.
     */
    async computeLiveDrivingMetrics(originLatLng, destLatLng) {
        if (!this.isReady || !this.RouteClass) return null;
        const metricKey = `eta:${originLatLng.lat.toFixed(4)},${originLatLng.lng.toFixed(4)}->${destLatLng.lat.toFixed(4)},${destLatLng.lng.toFixed(4)}`;
        if (this._metricsCache && this._metricsCache[metricKey]) {
            return this._metricsCache[metricKey];
        }
        if (this.routeErrorLatchedKey === metricKey) return null;

        try {
            const { routes } = await this.RouteClass.computeRoutes({
                origin: originLatLng,
                destination: destLatLng,
                travelMode: 'DRIVING',
                fields: ['durationMillis', 'distanceMeters']
            });
            if (routes && routes[0]) {
                const durationMs = Number(routes[0].durationMillis || 0);
                const distanceM = Number(routes[0].distanceMeters || 0);
                const result = {
                    durationMinutes: Math.max(1, Math.round(durationMs / 60000)),
                    distanceKm: Number((distanceM / 1000).toFixed(2))
                };
                this._metricsCache = this._metricsCache || {};
                this._metricsCache[metricKey] = result;
                return result;
            }
        } catch (err) {
            this.routeErrorLatchedKey = metricKey;
            console.warn('Google Maps anlık yol süresi hesaplanamadı:', err);
        }
        return null;
    }

    /**
     * Modern Routes API (Route.computeRoutes) ile gerçek yol rotası çizer ve aynı anda gerçek yol süresi/mesafesini döndürür.
     */
    async drawDrivingRoute(originLatLng, destLatLng, strokeColor = '#ea580c') {
        if (!this.isReady || !this.map) return null;

        const routeKey = `${originLatLng.lat.toFixed(4)},${originLatLng.lng.toFixed(4)}->${destLatLng.lat.toFixed(4)},${destLatLng.lng.toFixed(4)}:${strokeColor}`;
        if (routeKey === this.lastRouteKey && this.polylines.length > 0 && this.lastRouteMetrics) {
            return this.lastRouteMetrics;
        }
        this.lastRouteKey = routeKey;

        this.clearRoutePolylines();

        if (this.RouteClass && this.routeErrorLatchedKey !== routeKey) {
            try {
                const { routes } = await this.RouteClass.computeRoutes({
                    origin: originLatLng,
                    destination: destLatLng,
                    travelMode: 'DRIVING',
                    fields: ['durationMillis', 'distanceMeters', 'path']
                });

                if (routes && routes[0]) {
                    const lines = routes[0].createPolylines();
                    lines.forEach(line => {
                        line.setOptions({ strokeColor, strokeWeight: 5, strokeOpacity: 0.9 });
                        line.setMap(this.map);
                        this.polylines.push(line);
                    });

                    const durationMs = Number(routes[0].durationMillis || 0);
                    const distanceM = Number(routes[0].distanceMeters || 0);
                    this.lastRouteMetrics = {
                        durationMinutes: durationMs > 0 ? Math.max(1, Math.round(durationMs / 60000)) : null,
                        distanceKm: distanceM > 0 ? Number((distanceM / 1000).toFixed(2)) : null
                    };
                    return this.lastRouteMetrics;
                }
            } catch (err) {
                this.routeErrorLatchedKey = routeKey;
                console.warn('Route.computeRoutes kullanılamadı, standart polyline çiziliyor:', err);
            }
        }

        const fallbackLine = new this.PolylineClass({
            path: [originLatLng, destLatLng],
            geodesic: true,
            strokeColor,
            strokeOpacity: 0.88,
            strokeWeight: 4,
            map: this.map
        });
        this.polylines.push(fallbackLine);
        this.lastRouteMetrics = null;
        return null;
    }

    fitPoints(pointsArray) {
        if (!this.isReady || !this.map || !pointsArray || pointsArray.length === 0) return;
        const bounds = new this.LatLngBounds();
        pointsArray.forEach(pt => bounds.extend(pt));
        this.map.fitBounds(bounds, 70);
    }
}


/**
 * Kurumsal Hizmet Fişi ve Yönetici Operasyon Raporu (.PDF Yazdırma / İndirme) Üreticisi
 */
const LineAssistPdf = {
    printReceipt(req) {
        const win = window.open('', '_blank', 'width=840,height=900');
        if (!win) return;
        const price = (req.finalPrice ?? req.estimatedPrice ?? 0).toLocaleString('tr-TR');
        const driverName = req.assignedDriver?.fullName || req.driverName || 'Atanmış Kaptan';
        const truckPlate = req.assignedDriver?.truckPlate || req.driverTruckPlate || '-';

        win.document.write(`<!DOCTYPE html><html lang="tr"><head><meta charset="UTF-8"><title>LineAssist Hizmet Fişi - ${req.requestCode}</title>
        <style>
            body { font-family: 'Segoe UI', Arial, sans-serif; color: #0f172a; padding: 36px; }
            .hdr { display: flex; justify-content: space-between; align-items: center; border-bottom: 3px solid #0a365a; padding-bottom: 16px; }
            .logo-row { display: flex; align-items: center; gap: 12px; }
            .logo-row img { width: 58px; height: 58px; object-fit: contain; }
            h1 { margin: 0; font-size: 24px; color: #0a365a; }
            h1 span { color: #ea580c; }
            .box { border: 1px solid #cbd5e1; border-radius: 10px; padding: 18px; margin-top: 20px; }
            .row { display: flex; justify-content: space-between; padding: 8px 0; border-bottom: 1px dashed #e2e8f0; font-size: 14px; }
            .row:last-child { border-bottom: none; }
            .tot { background: #0a365a; color: #fff; padding: 14px 18px; border-radius: 10px; margin-top: 22px; display: flex; justify-content: space-between; font-size: 18px; font-weight: bold; }
            .ftr { margin-top: 32px; font-size: 12px; color: #64748b; text-align: center; }
        </style></head><body>
            <div class="hdr">
                <div class="logo-row">
                    <img src="${window.location.origin}/images/logo.png" alt="LineAssist" />
                    <div>
                        <h1>LINE<span>ASSIST</span></h1>
                        <small>7/24 Oto Kurtarma & Yol Yardım Hizmet Belgesi</small>
                    </div>
                </div>
                <div style="text-align:right;">
                    <strong>Belge / Çağrı No: ${req.requestCode}</strong><br/>
                    <small>Tarih: ${req.createdAt || new Date().toLocaleString('tr-TR')}</small>
                </div>
            </div>
            <div class="box">
                <div class="row"><span>Hizmet Durumu</span><strong>${req.statusText}</strong></div>
                <div class="row"><span>Çekilen Araç Plaka & Model</span><strong>${req.customerVehiclePlate} — ${req.customerVehicleModel}</strong></div>
                <div class="row"><span>Arıza / Çağrı Sebebi</span><strong>${req.breakdownTypeName || '-'}</strong></div>
                <div class="row"><span>Alış Noktası</span><strong>${req.pickupLocation?.address || '-'}</strong></div>
                <div class="row"><span>Teslim / Hedef Noktası</span><strong>${req.dropoffLocation?.address || '-'} (${req.towingDistanceKm} km)</strong></div>
                <div class="row"><span>Görevli Çekici & Sürücü</span><strong>${driverName} (${truckPlate})</strong></div>
                <div class="row"><span>Ödeme Yöntemi</span><strong>${req.paymentMethodName || '-'}</strong></div>
            </div>
            <div class="tot">
                <span>TOPLAM HİZMET TUTARI</span>
                <span>${price} ₺</span>
            </div>
            <div class="ftr">Bu belge LineAssist Oto Kurtarma ve Yol Yardım Sistemi (https://lineassist.com.tr • v1.1.2) tarafından elektronik olarak üretilmiştir.</div>
            <script>window.onload = () => { setTimeout(() => window.print(), 350); };<\/script>
        </body></html>`);
        win.document.close();
    }
};

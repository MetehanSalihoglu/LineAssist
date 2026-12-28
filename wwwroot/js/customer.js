// Müşteri Sayfası Kontrolcüsü (Google Maps Anlık Yol Süresi + 0545 660 25 59 Direkt Telefonla Çağrı)

let mapCtrl = null;
let customerProfile = null;
let customerRequests = [];
let selectedTruckCategory = 0;
let ratingStars = 5;

let pickupState = null;  // { lat, lng, address, mode: 'current_location' | 'map_selected' }
let dropoffState = null; // { lat, lng, address, mode: 'current_location' | 'map_selected' }
let activePickTarget = null;
let lastGoogleTowingMetrics = null; // { durationMinutes, distanceKm }
let activeDriverLiveEtaMin = null;

document.addEventListener('DOMContentLoaded', async () => {
    const session = LineAssistAuth.getSession();
    if (!session || session.role !== 'Customer') {
        window.location.href = '/';
        return;
    }

    mapCtrl = new LineAssistGoogleMapController('googleMapCanvas', handleMapCanvasClick);
    await mapCtrl.initialize();

    await loadCustomerDashboard(true);
    setInterval(() => loadCustomerDashboard(false), 4500);
});

async function loadCustomerDashboard(isFirstLoad) {
    try {
        const data = await LineAssistAuth.apiFetch('/api/customer/dashboard');
        customerProfile = data.customer;
        customerRequests = data.requests || [];

        const guestTag = customerProfile.isGuest ? ' (Misafir)' : '';
        LineAssistAuth.renderHeaderUserChip(
            'customerHeaderAvatar',
            'customerHeaderName',
            customerProfile.fullName,
            customerProfile.profilePhotoUrl,
            guestTag
        );

        if (isFirstLoad) {
            setupCustomerVehicles(customerProfile.vehicles || []);
        }

        await syncMapWithCustomerState();
        renderActiveAndPastRequests();
    } catch (err) {
        console.error(err);
    }
}

/* ==================== KONUM SEÇMEDEN DİREKT TELEFONLA ARAMA (0545 660 25 59) ==================== */
async function callDirectSupportAndDispatch() {
    try {
        const note = document.getElementById('custNotes')?.value || '';
        const created = await LineAssistAuth.apiFetch('/api/customer/requests/phone-call', {
            method: 'POST',
            body: JSON.stringify({ note })
        });
        showToast(`📞 0545 660 25 59 aranıyor... Çağrı kaydınız (${created.requestCode}) merkeze iletildi!`);
        await loadCustomerDashboard(false);
    } catch (err) {
        console.warn('Çağrı kaydı uyarısı:', err);
    }
    // Telefon uygulamasını / arama protokolünü doğrudan tetikle
    window.location.href = 'tel:+905456602559';
}

function setupCustomerVehicles(vehicles) {
    const wrap = document.getElementById('registeredVehicleWrap');
    const select = document.getElementById('savedVehiclesSelect');
    if (!vehicles || vehicles.length === 0) {
        wrap.classList.add('hidden');
        return;
    }
    wrap.classList.remove('hidden');
    select.innerHTML = vehicles.map((v, idx) =>
        `<option value="${idx}">${v.plateNumber} — ${v.brandAndModel}</option>`
    ).join('') + `<option value="manual">+ Farklı Araç Bilgisi Gir</option>`;
    onSavedVehicleSelect();
}

function onSavedVehicleSelect() {
    const val = document.getElementById('savedVehiclesSelect').value;
    if (val === 'manual' || !customerProfile?.vehicles) {
        document.getElementById('vehPlate').value = '';
        document.getElementById('vehModel').value = '';
        return;
    }
    const v = customerProfile.vehicles[Number(val)];
    if (v) {
        document.getElementById('vehPlate').value = v.plateNumber;
        document.getElementById('vehModel').value = v.brandAndModel;
        document.getElementById('vehType').value = v.vehicleType;
        onVehicleTypeChanged();
    }
}

function onVehicleTypeChanged() {
    const vType = Number(document.getElementById('vehType').value);
    if (vType === 2) pickTruckCategory(2);
    else if (vType === 4) pickTruckCategory(1);
    else pickTruckCategory(0);
}

function pickTruckCategory(cat) {
    selectedTruckCategory = cat;
    document.querySelectorAll('.truck-card').forEach(c => {
        c.classList.toggle('selected', Number(c.dataset.tcat) === cat);
    });
    updateQuote();
}

/* ==================== KONUM SEÇİMİ (MEVCUT KONUMUM VEYA HARİTADAN SEÇ) ==================== */

async function useCurrentLocationFor(target) {
    cancelMapPickMode();
    showToast('📍 Cihazınızın mevcut GPS konumu alınıyor...');
    try {
        const loc = await mapCtrl.getBrowserCurrentLocation();
        if (target === 'pickup') pickupState = { ...loc, mode: 'current_location' };
        else dropoffState = { ...loc, mode: 'current_location' };

        refreshLocationButtonsUI();
        await syncMapWithCustomerState();
        await updateQuote();
        showToast('✅ Mevcut konumunuz başarıyla ayarlandı.');
    } catch (err) {
        showToast('⚠️ ' + err.message);
    }
}

function startMapPickFor(target) {
    activePickTarget = target;
    document.getElementById('mapPickBanner').classList.remove('hidden');
    document.getElementById('mapPickInstruction').textContent = target === 'pickup'
        ? '📍 Aracın alınacağı noktaya Google Harita üzerinde tıklayın'
        : '🏁 Aracın çekileceği hedef noktaya Google Harita üzerinde tıklayın';
    refreshLocationButtonsUI();
}

function cancelMapPickMode() {
    activePickTarget = null;
    document.getElementById('mapPickBanner').classList.add('hidden');
    refreshLocationButtonsUI();
}

async function handleMapCanvasClick(loc) {
    if (!activePickTarget) return;

    if (activePickTarget === 'pickup') {
        pickupState = { ...loc, mode: 'map_selected' };
        showToast('📍 Alış konumu haritadan seçildi.');
    } else {
        dropoffState = { ...loc, mode: 'map_selected' };
        showToast('🏁 Hedef konum haritadan seçildi.');
    }

    cancelMapPickMode();
    refreshLocationButtonsUI();
    await syncMapWithCustomerState();
    await updateQuote();
}

function refreshLocationButtonsUI() {
    const btnPCurr = document.getElementById('btnPickupCurrent');
    const btnPMap = document.getElementById('btnPickupMap');
    const btnDCurr = document.getElementById('btnDropoffCurrent');
    const btnDMap = document.getElementById('btnDropoffMap');

    btnPCurr.className = 'loc-option-btn' + (pickupState?.mode === 'current_location' ? ' active' : '');
    btnPMap.className = 'loc-option-btn' + (activePickTarget === 'pickup' ? ' picking' : (pickupState?.mode === 'map_selected' ? ' active' : ''));

    btnDCurr.className = 'loc-option-btn' + (dropoffState?.mode === 'current_location' ? ' active' : '');
    btnDMap.className = 'loc-option-btn' + (activePickTarget === 'dropoff' ? ' picking' : (dropoffState?.mode === 'map_selected' ? ' active' : ''));

    document.getElementById('pickupAddressDisplay').innerHTML = pickupState
        ? `<strong>${pickupState.mode === 'current_location' ? '📍 Mevcut Konumum:' : '🗺️ Haritadan Seçildi:'}</strong> ${pickupState.address}`
        : 'Henüz alış konumu seçilmedi. Yukarıdaki iki seçenekten birini kullanın.';

    document.getElementById('dropoffAddressDisplay').innerHTML = dropoffState
        ? `<strong>${dropoffState.mode === 'current_location' ? '📍 Mevcut Konumum:' : '🗺️ Haritadan Seçildi:'}</strong> ${dropoffState.address}`
        : 'Henüz hedef nokta seçilmedi. Yukarıdaki iki seçenekten birini kullanın.';
}

/* ==================== ANLIK GOOGLE MAPS YOL SÜRESİ & FİYAT HESAPLAMA ==================== */

async function updateQuote() {
    const metaEl = document.getElementById('quoteMetaText');
    const subEl = document.getElementById('quoteSubDuration');
    const priceEl = document.getElementById('quotePriceText');

    if (!pickupState || !dropoffState) {
        metaEl.textContent = 'Alış ve hedef konumu seçiniz';
        subEl.textContent = 'Veya yukarıdan 0545 660 25 59 numaramızı direkt arayın';
        priceEl.textContent = '-- ₺';
        return;
    }

    try {
        // 1) Önce Google Maps Routes API'den Alış -> Hedef arasındaki gerçek karayolu mesafesini ve sürüş süresini al
        let liveTowMetrics = lastGoogleTowingMetrics;
        if (!liveTowMetrics && mapCtrl && mapCtrl.isReady) {
            liveTowMetrics = await mapCtrl.computeLiveDrivingMetrics(
                { lat: pickupState.lat, lng: pickupState.lng },
                { lat: dropoffState.lat, lng: dropoffState.lng }
            );
            lastGoogleTowingMetrics = liveTowMetrics;
        }

        const payMethod = Number(document.getElementById('paymentMethod').value);
        const isExpress = document.getElementById('servicePriority').value === 'express';

        const q = await LineAssistAuth.apiFetch('/api/customer/quote', {
            method: 'POST',
            body: JSON.stringify({
                pickupLat: pickupState.lat,
                pickupLng: pickupState.lng,
                dropoffLat: dropoffState.lat,
                dropoffLng: dropoffState.lng,
                googleRouteDistanceKm: liveTowMetrics?.distanceKm || null,
                truckCategory: selectedTruckCategory,
                breakdownType: Number(document.getElementById('breakdownType').value),
                isExpress,
                useInsuranceTariff: payMethod === 2,
                isNightTariff: false
            })
        });

        // 2) En yakın çekicinin müşteriye olan gerçek Google Maps sürüş süresini hesapla
        let driverArrivalMin = q.estimatedArrivalMinutes;
        let isGoogleLiveEta = false;
        if (mapCtrl && mapCtrl.isReady && q.nearestUnitOriginLat && q.nearestUnitOriginLng) {
            const approachMetrics = await mapCtrl.computeLiveDrivingMetrics(
                { lat: q.nearestUnitOriginLat, lng: q.nearestUnitOriginLng },
                { lat: pickupState.lat, lng: pickupState.lng }
            );
            if (approachMetrics && approachMetrics.durationMinutes) {
                driverArrivalMin = approachMetrics.durationMinutes;
                isGoogleLiveEta = true;
            }
        }

        const shownKm = liveTowMetrics?.distanceKm || q.distanceKm;
        const towDurationText = liveTowMetrics?.durationMinutes
            ? `Hedefe Sürüş Süresi: ${liveTowMetrics.durationMinutes} dk (Google Maps)`
            : `Çekici Sınıfı: ${q.truckCategoryName}`;

        metaEl.textContent = `${shownKm} km • Çekici Varışı: ${driverArrivalMin} dk${isGoogleLiveEta ? ' (Google Maps)' : ''}`;
        subEl.textContent = towDurationText;
        priceEl.textContent = `${q.estimatedPrice.toLocaleString('tr-TR')} ₺`;
    } catch (err) {
        console.error(err);
    }
}

async function submitTowCall() {
    const plate = document.getElementById('vehPlate').value.trim();
    const model = document.getElementById('vehModel').value.trim();

    if (!plate || !model) {
        showToast('⚠️ Lütfen aracınızın plaka ve marka/model bilgisini girin.');
        return;
    }
    if (!pickupState || !dropoffState) {
        showToast('⚠️ Konum seçmeden çağırmak için üstteki "0545 660 25 59 — Hemen Ara" butonunu kullanabilir veya haritadan alış/hedef noktası seçebilirsiniz.');
        return;
    }

    try {
        const created = await LineAssistAuth.apiFetch('/api/customer/requests', {
            method: 'POST',
            body: JSON.stringify({
                vehiclePlate: plate,
                vehicleModel: model,
                customerVehicleType: Number(document.getElementById('vehType').value),
                requestedTruckCategory: selectedTruckCategory,
                breakdownType: Number(document.getElementById('breakdownType').value),
                pickupLat: pickupState.lat,
                pickupLng: pickupState.lng,
                pickupAddress: pickupState.address,
                pickupSelectionMode: pickupState.mode,
                dropoffLat: dropoffState.lat,
                dropoffLng: dropoffState.lng,
                dropoffAddress: dropoffState.address,
                dropoffSelectionMode: dropoffState.mode,
                googleRouteDistanceKm: lastGoogleTowingMetrics?.distanceKm || null,
                paymentMethod: Number(document.getElementById('paymentMethod').value),
                isExpress: document.getElementById('servicePriority').value === 'express',
                isNightTariff: false,
                notes: document.getElementById('custNotes').value
            })
        });

        showToast(`🚨 ${created.requestCode} numaralı çekici çağrınız kaydedildi!`);
        document.getElementById('custNotes').value = '';
        await loadCustomerDashboard(false);
    } catch (err) {
        showToast('⚠️ ' + err.message);
    }
}

function renderActiveAndPastRequests() {
    const activeReq = customerRequests.find(r => r.statusKey !== 'Completed' && r.statusKey !== 'Cancelled');
    const activeCard = document.getElementById('activeRequestCard');

    if (activeReq) {
        activeCard.classList.remove('hidden');
        const steps = [
            { k: 'Pending', l: 'Çağrı' },
            { k: 'Accepted', l: 'Kabul' },
            { k: 'DriverEnRoute', l: 'Yolda' },
            { k: 'Arrived', l: 'Olay Yeri' },
            { k: 'Towing', l: 'Çekiliyor' }
        ];
        const currIdx = steps.findIndex(s => s.k === activeReq.statusKey);
        const stepper = steps.map((s, idx) =>
            `<div class="step-node ${idx < currIdx ? 'done' : (idx === currIdx ? 'current' : '')}">${s.l}</div>`
        ).join('');

        const liveEtaLine = activeDriverLiveEtaMin
            ? `<div style="font-size:0.8rem;color:#15803d;font-weight:800;margin-top:4px;">🗺️ Google Maps Canlı Yol Süresi: ${activeDriverLiveEtaMin} dakika</div>`
            : '';

        const drvBox = activeReq.assignedDriver ? `
            <div style="background:#f8fafc;border:1px solid #e2e8f0;padding:11px;border-radius:10px;margin-top:10px;">
                <strong>👨‍✈️ Sürücü: ${activeReq.assignedDriver.fullName} (⭐ ${activeReq.assignedDriver.averageRating})</strong>
                <div style="font-size:0.8rem;color:#334155;margin-top:3px;">
                    🚛 Plaka: <strong>${activeReq.assignedDriver.truckPlate}</strong> • ${activeReq.assignedDriver.truckModel}
                </div>
                <div style="font-size:0.8rem;color:#ea580c;font-weight:700;margin-top:2px;">
                    📞 Sürücü Tel: <a href="tel:${activeReq.assignedDriver.phoneNumber}" style="color:#ea580c;">${activeReq.assignedDriver.phoneNumber}</a>
                </div>
                ${liveEtaLine}
            </div>
        ` : `
            <div style="background:#fff7ed;border:1px solid #fed7aa;padding:10px;border-radius:10px;margin-top:10px;font-size:0.81rem;color:#9a3412;">
                📡 Çağrınız sürücülere iletildi. Acil destek için <a href="tel:+905456602559" style="color:#9a3412;font-weight:800;">0545 660 25 59</a> hattımızı arayabilirsiniz.
            </div>
        `;

        const canCancel = ['Pending', 'Accepted', 'DriverEnRoute'].includes(activeReq.statusKey);

        activeCard.innerHTML = `
            <div style="display:flex;justify-content:space-between;align-items:center;">
                <div>
                    <span class="code-chip">${activeReq.requestCode}</span>
                    <strong style="margin-left:6px;color:#0a365a;">${activeReq.statusText}</strong>
                </div>
                <strong style="color:#ea580c;font-size:1.1rem;">${activeReq.estimatedPrice.toLocaleString('tr-TR')} ₺</strong>
            </div>
            <div class="status-stepper">${stepper}</div>
            <div style="font-size:0.8rem;color:#334155;line-height:1.5;">
                🚗 <strong>${activeReq.customerVehiclePlate}</strong> (${activeReq.customerVehicleModel}) — ${activeReq.breakdownTypeName}<br/>
                📍 <strong>Alış:</strong> ${activeReq.pickupLocation.address}<br/>
                🏁 <strong>Hedef:</strong> ${activeReq.dropoffLocation.address} (${activeReq.towingDistanceKm} km)
            </div>
            ${drvBox}
            ${canCancel ? `<button class="btn-danger-outline mt-10" onclick="cancelMyRequest('${activeReq.id}')">✕ Çağrıyı İptal Et</button>` : ''}
        `;
    } else {
        activeCard.classList.add('hidden');
    }

    const pastContainer = document.getElementById('pastRequestsContainer');
    const past = customerRequests.filter(r => r.statusKey === 'Completed' || r.statusKey === 'Cancelled');
    if (past.length === 0) {
        pastContainer.innerHTML = `<p style="font-size:0.82rem;color:#64748b;">Henüz tamamlanmış çekici talebiniz bulunmuyor.</p>`;
    } else {
        pastContainer.innerHTML = past.map(r => `
            <div class="req-card">
                <div style="display:flex;justify-content:space-between;align-items:center;">
                    <span class="code-chip">${r.requestCode}</span>
                    <div style="display:flex;align-items:center;gap:8px;">
                        <strong>${r.statusText} • ${(r.finalPrice ?? r.estimatedPrice).toLocaleString('tr-TR')} ₺</strong>
                        <button type="button" class="btn-ghost" style="padding:5px 10px;font-size:0.74rem;" onclick='LineAssistPdf.printReceipt(${JSON.stringify(r).replace(/'/g, "&#39;")})'>📄 Hizmet Fişi (.PDF)</button>
                    </div>
                </div>
                <div style="font-size:0.79rem;color:#475569;margin-top:6px;">
                    ${r.customerVehiclePlate} (${r.customerVehicleModel})<br/>
                    📍 ${r.pickupLocation.address} ➔ 🏁 ${r.dropoffLocation.address}
                </div>
                ${r.statusKey === 'Completed' && !r.driverRatingScore ? `
                    <div style="background:#fff7ed;padding:10px;border-radius:9px;margin-top:8px;">
                        <strong style="font-size:0.79rem;">Hizmeti Puanlayın:</strong>
                        <div style="display:flex;gap:5px;margin:6px 0;">
                            ${[1,2,3,4,5].map(s => `<button type="button" class="btn-ghost" style="${ratingStars===s?'background:#ea580c;color:#fff;':''}" onclick="setStars(${s})">${s} ★</button>`).join('')}
                        </div>
                        <div style="display:flex;gap:6px;">
                            <input id="revInput-${r.id}" class="input-control" placeholder="Yorumunuz..." />
                            <button class="btn-navy" onclick="sendRating('${r.id}')">Gönder</button>
                        </div>
                    </div>
                ` : (r.driverRatingScore ? `<div style="font-size:0.76rem;color:#166534;margin-top:5px;">Puanınız: ${r.driverRatingScore}/5 ★ — "${r.driverReviewComment}"</div>` : '')}
            </div>
        `).join('');
    }
}

function setStars(s) {
    ratingStars = s;
    renderActiveAndPastRequests();
}

async function sendRating(reqId) {
    const comment = document.getElementById(`revInput-${reqId}`)?.value || '';
    try {
        await LineAssistAuth.apiFetch(`/api/customer/requests/${reqId}/rate`, {
            method: 'POST',
            body: JSON.stringify({ score: ratingStars, comment })
        });
        showToast('⭐ Değerlendirmeniz kaydedildi!');
        await loadCustomerDashboard(false);
    } catch (err) {
        showToast('⚠️ ' + err.message);
    }
}

async function cancelMyRequest(reqId) {
    try {
        await LineAssistAuth.apiFetch(`/api/customer/requests/${reqId}/cancel`, {
            method: 'POST',
            body: JSON.stringify({ reason: 'Müşteri talebi iptal etti.' })
        });
        showToast('Çağrınız iptal edildi.');
        await loadCustomerDashboard(false);
    } catch (err) {
        showToast('⚠️ ' + err.message);
    }
}

async function syncMapWithCustomerState() {
    activeDriverLiveEtaMin = null;
    if (!mapCtrl || !mapCtrl.isReady) return;
    mapCtrl.clearOverlays();

    const activeReq = customerRequests.find(r => r.statusKey !== 'Completed' && r.statusKey !== 'Cancelled');
    if (activeReq) {
        const p = { lat: activeReq.pickupLocation.latitude, lng: activeReq.pickupLocation.longitude };
        const d = { lat: activeReq.dropoffLocation.latitude, lng: activeReq.dropoffLocation.longitude };

        mapCtrl.addBadgeMarker(p.lat, p.lng, 'pickup', `🚨 Alış (${activeReq.customerVehiclePlate})`, `<strong>Alış Noktası</strong><br/>${activeReq.pickupLocation.address}`);
        mapCtrl.addBadgeMarker(d.lat, d.lng, 'dropoff', '🏁 Hedef Nokta', `<strong>Hedef Nokta</strong><br/>${activeReq.dropoffLocation.address}`);

        if (activeReq.assignedDriver) {
            const drv = {
                lat: activeReq.assignedDriver.currentLocation.latitude,
                lng: activeReq.assignedDriver.currentLocation.longitude
            };
            mapCtrl.addBadgeMarker(drv.lat, drv.lng, 'truck-busy', `🚛 ${activeReq.assignedDriver.truckPlate}`,
                `<strong>Kaptan ${activeReq.assignedDriver.fullName}</strong><br/>${activeReq.assignedDriver.truckModel}`);

            const target = activeReq.statusKey === 'Towing' ? d : p;
            const liveMetrics = await mapCtrl.drawDrivingRoute(drv, target, '#ea580c');
            if (liveMetrics && liveMetrics.durationMinutes) {
                activeDriverLiveEtaMin = liveMetrics.durationMinutes;
            }
        } else {
            await mapCtrl.drawDrivingRoute(p, d, '#0a365a');
        }
        return;
    }

    if (pickupState) {
        mapCtrl.addBadgeMarker(pickupState.lat, pickupState.lng, 'pickup', '📍 A: Alış Noktası', pickupState.address);
    }
    if (dropoffState) {
        mapCtrl.addBadgeMarker(dropoffState.lat, dropoffState.lng, 'dropoff', '🏁 B: Hedef Nokta', dropoffState.address);
    }
    if (pickupState && dropoffState) {
        const routeMetrics = await mapCtrl.drawDrivingRoute(
            { lat: pickupState.lat, lng: pickupState.lng },
            { lat: dropoffState.lat, lng: dropoffState.lng },
            '#0a365a'
        );
        if (routeMetrics) {
            lastGoogleTowingMetrics = routeMetrics;
        }
    } else {
        lastGoogleTowingMetrics = null;
        mapCtrl.clearRoutePolylines();
    }
}

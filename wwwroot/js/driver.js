// Çekici Sürücüsü Operasyon Sayfası Kontrolcüsü (Zorunlu Giriş + Google Maps Sürüş Yönetimi)

let mapCtrl = null;
let driverState = null;
let activeMission = null;
let pendingList = [];
let completedList = [];

document.addEventListener('DOMContentLoaded', async () => {
    const session = LineAssistAuth.getSession();
    if (!session || session.role !== 'Driver') {
        window.location.href = '/';
        return;
    }

    mapCtrl = new LineAssistGoogleMapController('googleMapCanvas');
    await mapCtrl.initialize();

    await refreshDriverDashboard(true);
    setInterval(() => refreshDriverDashboard(false), 4000);
});

async function refreshDriverDashboard(isFirst) {
    try {
        const data = await LineAssistAuth.apiFetch('/api/driver/dashboard');
        driverState = data.driver;
        activeMission = data.activeMission;
        pendingList = data.pendingRequests || [];
        completedList = data.completedRequests || [];

        renderDriverSummary();
        renderActiveMission();
        renderIncomingPool();
        renderCompletedHistory();
        await renderDriverMap(isFirst);
    } catch (err) {
        console.error(err);
    }
}

function renderDriverSummary() {
    if (!driverState) return;
    LineAssistAuth.renderHeaderUserChip(
        'driverHeaderAvatar',
        'driverHeaderName',
        `Kaptan ${driverState.fullName}`,
        driverState.profilePhotoUrl,
        ` (${driverState.truck.plateNumber})`
    );
    document.getElementById('drvTruckTitle').textContent = `${driverState.truck.brandModel} • ${driverState.truck.categoryDisplayName}`;
    document.getElementById('drvLocationLabel').textContent = `📍 Konumum: ${driverState.currentLocation.address}`;

    document.getElementById('drvKpiRating').textContent = `⭐ ${driverState.averageRating}`;
    document.getElementById('drvKpiJobs').textContent = `${driverState.totalCompletedJobs} Görev`;
    document.getElementById('drvKpiWallet').textContent = `${driverState.walletBalance.toLocaleString('tr-TR')} ₺`;

    const dutyBtn = document.getElementById('btnDutyStatus');
    if (driverState.isOnDuty) {
        dutyBtn.textContent = driverState.isAvailable ? '🟢 Müsait (Mesaide)' : '🟠 Aktif Görevde';
        dutyBtn.style.background = '#dcfce7';
        dutyBtn.style.color = '#166534';
    } else {
        dutyBtn.textContent = '🔴 Mesai Dışı';
        dutyBtn.style.background = '#fee2e2';
        dutyBtn.style.color = '#991b1b';
    }
}

function renderActiveMission() {
    const card = document.getElementById('driverActiveJobCard');
    if (!activeMission) {
        card.classList.add('hidden');
        return;
    }

    card.classList.remove('hidden');
    let actionButton = '';
    if (activeMission.statusKey === 'Accepted') {
        actionButton = `<button class="btn-orange w-full" onclick="advanceJob('${activeMission.id}', 'enroute')">🚀 Sürüşe Çık (Müşteriye Hareket Et)</button>`;
    } else if (activeMission.statusKey === 'DriverEnRoute') {
        actionButton = `<button class="btn-orange w-full" onclick="advanceJob('${activeMission.id}', 'arrived')">📍 Müşteri Konumuna Ulaştım (Aracı Yükle)</button>`;
    } else if (activeMission.statusKey === 'Arrived') {
        actionButton = `<button class="btn-orange w-full" onclick="advanceJob('${activeMission.id}', 'towing')">⛓️ Araç Yüklendi — Hedefe Çekmeye Başla</button>`;
    } else if (activeMission.statusKey === 'Towing') {
        actionButton = `<button class="btn-success w-full" onclick="advanceJob('${activeMission.id}', 'complete')">🏁 Aracı Hedefe Teslim Et &amp; Görevi Tamamla</button>`;
    }

    card.innerHTML = `
        <div style="display:flex;justify-content:space-between;align-items:center;">
            <div>
                <span class="code-chip">AKTİF GÖREV • ${activeMission.requestCode}</span>
                <strong style="margin-left:6px;color:#ea580c;">${activeMission.statusText}</strong>
            </div>
            <strong style="font-size:1.15rem;color:#0a365a;">${activeMission.estimatedPrice.toLocaleString('tr-TR')} ₺</strong>
        </div>
        <div style="font-size:0.82rem;color:#1e293b;line-height:1.55;margin-top:10px;">
            👤 <strong>Müşteri:</strong> ${activeMission.customer.fullName} — 📞 <strong>${activeMission.customer.phoneNumber}</strong><br/>
            🚗 <strong>Çekilecek Araç:</strong> ${activeMission.customerVehiclePlate} • ${activeMission.customerVehicleModel} (${activeMission.breakdownTypeName})<br/>
            📍 <strong>Alınacak Konum:</strong> ${activeMission.pickupLocation.address}<br/>
            🏁 <strong>Götürülecek Hedef:</strong> ${activeMission.dropoffLocation.address} (${activeMission.towingDistanceKm} km)<br/>
            💳 <strong>Ödeme:</strong> ${activeMission.paymentMethodName}
            ${activeMission.customerNotes ? `<br/>💬 <strong>Müşteri Notu:</strong> <em>"${activeMission.customerNotes}"</em>` : ''}
        </div>
        <div class="mt-12">
            ${actionButton}
        </div>
    `;
}

function renderIncomingPool() {
    const container = document.getElementById('incomingRequestsContainer');
    if (pendingList.length === 0) {
        container.innerHTML = `<p style="font-size:0.82rem;color:#64748b;">Şu anda bekleyen yeni çekici çağrısı bulunmuyor.</p>`;
        return;
    }

    container.innerHTML = pendingList.map(r => `
        <div class="req-card">
            <div style="display:flex;justify-content:space-between;align-items:center;">
                <div>
                    <span class="code-chip">${r.requestCode}</span>
                    <span style="font-size:0.75rem;font-weight:700;color:#0a365a;margin-left:6px;">Size ${r.distanceFromDriverKm} km uzaklıkta</span>
                </div>
                <strong style="color:#ea580c;font-size:1.05rem;">${r.estimatedPrice.toLocaleString('tr-TR')} ₺</strong>
            </div>
            <div style="font-size:0.8rem;color:#334155;line-height:1.5;margin-top:8px;">
                👤 <strong>${r.customer.fullName}</strong> (${r.customer.phoneNumber})<br/>
                🚗 <strong>${r.customerVehiclePlate}</strong> — ${r.customerVehicleModel} (${r.customerVehicleTypeName})<br/>
                ⚠️ <strong>Sebep:</strong> ${r.breakdownTypeName}<br/>
                📍 <strong>Alış:</strong> ${r.pickupLocation.address}<br/>
                🏁 <strong>Hedef:</strong> ${r.dropoffLocation.address} (${r.towingDistanceKm} km)
                ${r.customerNotes ? `<br/>💬 <em>"${r.customerNotes}"</em>` : ''}
            </div>
            <div style="display:flex;gap:8px;margin-top:10px;">
                ${r.isCompatibleWithMyTruck
                    ? `<button class="btn-orange" style="flex:1;" onclick="acceptCall('${r.id}')">✅ İsteği Kabul Et &amp; Sürüşe Başla</button>`
                    : `<div style="flex:1;font-size:0.76rem;color:#991b1b;background:#fef2f2;padding:8px;border-radius:8px;">Bu araç tipi çekiciniz (${driverState.truck.categoryDisplayName}) ile uyumlu değil.</div>`
                }
                <button class="btn-ghost" onclick="focusIncomingOnMap('${r.id}')">🗺️ Gör</button>
            </div>
        </div>
    `).join('');
}

function renderCompletedHistory() {
    const container = document.getElementById('completedJobsContainer');
    if (completedList.length === 0) {
        container.innerHTML = `<p style="font-size:0.82rem;color:#64748b;">Tamamlanmış sürüş kaydı henüz yok.</p>`;
        return;
    }

    container.innerHTML = completedList.map(r => `
        <div class="req-card" style="display:flex;justify-content:space-between;align-items:center;">
            <div>
                <strong>${r.requestCode} • ${r.customerVehiclePlate}</strong>
                <div style="font-size:0.75rem;color:#64748b;">${r.dropoffLocation.address}</div>
            </div>
            <div style="text-align:right;display:flex;align-items:center;gap:10px;">
                <div>
                    <strong style="color:#10b981;">+${Math.round((r.finalPrice || r.estimatedPrice) * 0.82).toLocaleString('tr-TR')} ₺</strong>
                    <div style="font-size:0.72rem;color:#64748b;">${r.driverRatingScore ? `⭐ ${r.driverRatingScore}/5` : 'Tamamlandı'}</div>
                </div>
                <button type="button" class="btn-ghost" style="padding:6px 10px;font-size:0.74rem;" onclick='LineAssistPdf.printReceipt(${JSON.stringify(r).replace(/'/g, "&#39;")})'>📄 Fiş (.PDF)</button>
            </div>
        </div>
    `).join('');
}

async function acceptCall(reqId) {
    try {
        const res = await LineAssistAuth.apiFetch(`/api/driver/requests/${reqId}/accept`, { method: 'POST' });
        showToast(`✅ ${res.requestCode} çağrısını kabul ettiniz! Müşteriye doğru sürüşe başlayabilirsiniz.`);
        await refreshDriverDashboard(true);
    } catch (err) {
        showToast('⚠️ ' + err.message);
    }
}

async function advanceJob(reqId, action) {
    try {
        const res = await LineAssistAuth.apiFetch(`/api/driver/requests/${reqId}/advance`, {
            method: 'POST',
            body: JSON.stringify({ action })
        });
        showToast(`🚛 Görev durumu güncellendi: ${res.statusText}`);
        await refreshDriverDashboard(false);
    } catch (err) {
        showToast('⚠️ ' + err.message);
    }
}

async function toggleMyDuty() {
    if (!driverState) return;
    try {
        await LineAssistAuth.apiFetch('/api/driver/duty', {
            method: 'POST',
            body: JSON.stringify({ isOnDuty: !driverState.isOnDuty })
        });
        await refreshDriverDashboard(false);
    } catch (err) {
        showToast('⚠️ ' + err.message);
    }
}

async function syncMyRealGps() {
    showToast('📍 Cihaz GPS konumunuz alınıyor...');
    try {
        const loc = await mapCtrl.getBrowserCurrentLocation();
        await LineAssistAuth.apiFetch('/api/driver/location', {
            method: 'POST',
            body: JSON.stringify({ lat: loc.lat, lng: loc.lng, address: loc.address })
        });
        showToast('✅ Çekici konumunuz Google Maps üzerinde güncellendi.');
        await refreshDriverDashboard(false);
    } catch (err) {
        showToast('⚠️ ' + err.message);
    }
}

async function renderDriverMap(fitBoundsNow) {
    if (!mapCtrl || !mapCtrl.isReady || !driverState) return;
    mapCtrl.clearOverlays();

    const myPos = {
        lat: driverState.currentLocation.latitude,
        lng: driverState.currentLocation.longitude
    };

    mapCtrl.addBadgeMarker(
        myPos.lat, myPos.lng,
        driverState.isAvailable ? 'truck-avail' : 'truck-busy',
        `🚛 Ben (${driverState.truck.plateNumber})`,
        `<strong>${driverState.fullName}</strong><br/>${driverState.truck.brandModel}`
    );

    if (activeMission) {
        const p = { lat: activeMission.pickupLocation.latitude, lng: activeMission.pickupLocation.longitude };
        const d = { lat: activeMission.dropoffLocation.latitude, lng: activeMission.dropoffLocation.longitude };

        mapCtrl.addBadgeMarker(p.lat, p.lng, 'pickup', `🚨 Alış (${activeMission.customerVehiclePlate})`, activeMission.pickupLocation.address);
        mapCtrl.addBadgeMarker(d.lat, d.lng, 'dropoff', '🏁 Teslim Hedefi', activeMission.dropoffLocation.address);

        const navTarget = activeMission.statusKey === 'Towing' ? d : p;
        await mapCtrl.drawDrivingRoute(myPos, navTarget, '#ea580c');

        if (fitBoundsNow) {
            mapCtrl.fitPoints([myPos, p, d]);
        }
        return;
    }

    mapCtrl.clearRoutePolylines();
    pendingList.forEach(r => {
        mapCtrl.addBadgeMarker(
            r.pickupLocation.latitude,
            r.pickupLocation.longitude,
            'pickup',
            `🚨 ${r.requestCode} (${r.estimatedPrice}₺)`,
            `<strong>${r.customer.fullName}</strong><br/>${r.customerVehiclePlate} — ${r.breakdownTypeName}<br/>${r.pickupLocation.address}`
        );
    });
}

function focusIncomingOnMap(reqId) {
    const r = pendingList.find(x => x.id === reqId);
    if (!r || !mapCtrl || !mapCtrl.isReady) return;
    mapCtrl.fitPoints([
        { lat: driverState.currentLocation.latitude, lng: driverState.currentLocation.longitude },
        { lat: r.pickupLocation.latitude, lng: r.pickupLocation.longitude },
        { lat: r.dropoffLocation.latitude, lng: r.dropoffLocation.longitude }
    ]);
}

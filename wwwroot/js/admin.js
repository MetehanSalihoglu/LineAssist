// Site Yöneticisi (Admin) Paneli — Sürücü Veritabanı (drivers.db), Tam Elle Düzenleme (CRUD) ve İşlem Logları (AuditLogs)

let adminData = null;
let adminMapCtrl = null;
let isEditingInline = false;

document.addEventListener('DOMContentLoaded', async () => {
    const session = LineAssistAuth.getSession();
    if (session && session.role === 'Admin') {
        await unlockAdminDashboard();
    }
});

async function handleAdminLogin(e) {
    e.preventDefault();
    try {
        const res = await LineAssistAuth.apiFetch('/api/auth/admin/login', {
            method: 'POST',
            body: JSON.stringify({
                identifier: document.getElementById('admEmail').value,
                password: document.getElementById('admPwd').value
            })
        });
        LineAssistAuth.saveSession(res.session);
        await unlockAdminDashboard();
    } catch (err) {
        showToast('⚠️ ' + err.message);
    }
}

async function unlockAdminDashboard() {
    document.getElementById('adminLoginGate').classList.add('hidden');
    document.getElementById('adminDashboardContent').classList.remove('hidden');
    document.getElementById('adminUserPill').classList.remove('hidden');
    document.getElementById('btnAdminLogout').classList.remove('hidden');

    const session = LineAssistAuth.getSession();
    if (session) {
        LineAssistAuth.renderHeaderUserChip('adminHeaderAvatar', 'adminHeaderName', session.fullName, session.profilePhotoUrl);
    }

    adminMapCtrl = new LineAssistGoogleMapController('googleMapCanvas');
    await adminMapCtrl.initialize();

    await loadAdminOverview();
    setInterval(() => {
        // Kullanıcı tabloda aktif bir hücre düzenliyorsa veya düzenleme modalı açıksa otomatik yenilemeyi beklet
        const activeTag = document.activeElement?.tagName;
        const modalOpen = !document.getElementById('adminEditModal').classList.contains('hidden');
        if (!modalOpen && activeTag !== 'INPUT' && activeTag !== 'SELECT' && activeTag !== 'TEXTAREA') {
            loadAdminOverview();
        }
    }, 6000);
}

function switchAdminTab(tabName) {
    document.querySelectorAll('.admin-tab-btn').forEach(b => {
        b.classList.toggle('active', b.dataset.atab === tabName);
    });
    document.querySelectorAll('.admin-tab-pane').forEach(p => {
        p.classList.toggle('hidden', p.id !== `atab-${tabName}`);
    });
}

async function loadAdminOverview() {
    try {
        adminData = await LineAssistAuth.apiFetch('/api/admin/overview');
        if (adminData.adminProfile) {
            LineAssistAuth.renderHeaderUserChip(
                'adminHeaderAvatar',
                'adminHeaderName',
                adminData.adminProfile.fullName,
                adminData.adminProfile.profilePhotoUrl
            );
        }
        populateVehicleDropdownForNewDriver(adminData.vehicles);
        renderKpis(adminData.kpis);
        renderDriversTable(adminData.fleetDrivers);
        renderVehiclesTable(adminData.vehicles);
        renderRequestsTable(adminData.requests);
        renderCustomersTable(adminData.customers);
        renderAuditLogsTable(adminData.auditLogs || []);
        renderSelectedDbTable();
        renderFleetMap(adminData.fleetDrivers, adminData.requests);
    } catch (err) {
        console.error(err);
    }
}

function populateVehicleDropdownForNewDriver(vehicles) {
    const sel = document.getElementById('newDrvExistingVehicle');
    if (!sel) return;
    const prev = sel.value;
    sel.innerHTML = `<option value="">+ Yeni Çekici Aracı Oluşturarak Ata</option>` +
        vehicles.map(v => `<option value="${v.id}">${v.plateNumber} — ${v.brandModel} (${v.categoryDisplayName})</option>`).join('');
    if (prev) sel.value = prev;
}

function onPickExistingVehicleForNewDriver() {
    const val = document.getElementById('newDrvExistingVehicle').value;
    document.getElementById('newDriverVehicleFields').classList.toggle('hidden', Boolean(val));
}

function renderKpis(k) {
    document.getElementById('adminKpiGrid').innerHTML = `
        <div class="kpi-tile">
            <small>Filo Çekici Envanteri</small>
            <strong>${k.totalFleetVehicles} Araç</strong>
        </div>
        <div class="kpi-tile">
            <small>Müsait / Görevde Sürücü</small>
            <strong>${k.availableDrivers} / ${k.busyDrivers}</strong>
        </div>
        <div class="kpi-tile">
            <small>Aktif / Toplam Çağrı</small>
            <strong>${k.activeRequests} / ${k.totalRequests}</strong>
        </div>
        <div class="kpi-tile">
            <small>Denetim Log Kaydı</small>
            <strong>${k.totalAuditLogs ?? 0} İşlem</strong>
        </div>
        <div class="kpi-tile">
            <small>Tamamlanan Ciro</small>
            <strong style="color:#ea580c;">${k.totalRevenue.toLocaleString('tr-TR')} ₺</strong>
        </div>
    `;
}

/* ==================== 1. SÜRÜCÜLER TABLOSU (DÜZENLE & KALDIR) ==================== */

function renderDriversTable(drivers) {
    document.getElementById('adminDriversTable').innerHTML = `
        <table class="data-table">
            <thead>
                <tr>
                    <th>Sürücü Ad Soyad</th>
                    <th>İletişim &amp; Giriş E-Posta</th>
                    <th>Zimmetli Çekici</th>
                    <th>Durum</th>
                    <th>Anlık Konum</th>
                    <th>Görev / Puan</th>
                    <th>Cüzdan</th>
                    <th>İşlemler</th>
                </tr>
            </thead>
            <tbody>
                ${drivers.map(d => `
                    <tr>
                        <td><strong>${d.fullName}</strong><br/><small style="color:#64748b;">${d.licenseCode} • ${d.experienceYears} Yıl</small></td>
                        <td>${d.phoneNumber}<br/><small style="color:#64748b;">${d.email}</small></td>
                        <td><strong>${d.truck.plateNumber}</strong><br/><small>${d.truck.brandModel}</small></td>
                        <td>
                            <span class="status-pill ${!d.isOnDuty ? 'gray' : (d.isAvailable ? 'green' : 'orange')}">
                                ${!d.isOnDuty ? 'Mesai Dışı' : (d.isAvailable ? 'Müsait' : 'Görevde')}
                            </span>
                        </td>
                        <td>${d.currentLocation.address}</td>
                        <td>${d.totalCompletedJobs} • ⭐ ${d.averageRating}</td>
                        <td><strong>${d.walletBalance.toLocaleString('tr-TR')} ₺</strong></td>
                        <td style="white-space:nowrap;">
                            <button class="btn-ghost" style="padding:5px 9px;font-size:0.76rem;" onclick="openEditDriverModal('${d.id}')">✏️ Düzenle</button>
                            <button class="btn-danger-outline" style="padding:5px 9px;font-size:0.76rem;" onclick="handleDeleteDriver('${d.id}', '${d.fullName.replace(/'/g, '')}')">🗑️ Kaldır</button>
                        </td>
                    </tr>
                `).join('')}
            </tbody>
        </table>
    `;
}

function openEditDriverModal(driverId) {
    const d = adminData.fleetDrivers.find(x => x.id === driverId);
    if (!d) return;

    const vehicleOptions = adminData.vehicles.map(v =>
        `<option value="${v.id}" ${v.id === d.truck.id ? 'selected' : ''}>${v.plateNumber} — ${v.brandModel}</option>`
    ).join('');

    document.getElementById('editModalTitle').textContent = `👨‍✈️ Sürücü Düzenle: ${d.fullName}`;
    document.getElementById('editModalBody').innerHTML = `
        <form onsubmit="submitEditDriver(event, '${d.id}')">
            <div class="grid-2">
                <div><label class="field-label">Ad Soyad</label><input id="edDrvName" class="input-control" value="${d.fullName}" required /></div>
                <div><label class="field-label">Telefon</label><input id="edDrvPhone" class="input-control" value="${d.phoneNumber}" required /></div>
            </div>
            <div class="grid-2 mt-8">
                <div><label class="field-label">E-Posta</label><input id="edDrvEmail" type="email" class="input-control" value="${d.email}" required /></div>
                <div><label class="field-label">Yeni Şifre (Boşsa Değişmez)</label><input id="edDrvPwd" type="password" class="input-control" placeholder="Değiştirmek için yazın" /></div>
            </div>
            <div class="grid-2 mt-8">
                <div><label class="field-label">Ehliyet / SRC</label><input id="edDrvLic" class="input-control" value="${d.licenseCode}" required /></div>
                <div><label class="field-label">Deneyim (Yıl)</label><input id="edDrvExp" type="number" class="input-control" value="${d.experienceYears}" required /></div>
            </div>
            <div class="grid-2 mt-8">
                <div><label class="field-label">Cüzdan Bakiyesi (₺)</label><input id="edDrvWallet" type="number" step="0.01" class="input-control" value="${d.walletBalance}" required /></div>
                <div><label class="field-label">Zimmetli Çekici Aracı</label><select id="edDrvVehicle" class="input-control">${vehicleOptions}</select></div>
            </div>
            <div class="mt-8">
                <label class="field-label">IBAN Numarası</label>
                <input id="edDrvIban" class="input-control" value="${d.ibanNumber || ''}" />
            </div>
            <div class="mt-8">
                <label class="field-label">Mevcut Bölge / Adres Etiketi</label>
                <input id="edDrvAddr" class="input-control" value="${d.currentLocation.address}" />
            </div>
            <div class="grid-2 mt-10">
                <label style="display:flex;align-items:center;gap:8px;font-weight:700;font-size:0.83rem;">
                    <input id="edDrvDuty" type="checkbox" ${d.isOnDuty ? 'checked' : ''} /> Mesaide (Aktif)
                </label>
                <label style="display:flex;align-items:center;gap:8px;font-weight:700;font-size:0.83rem;">
                    <input id="edDrvAvail" type="checkbox" ${d.isAvailable ? 'checked' : ''} /> Çağrıya Müsait
                </label>
            </div>
            <button type="submit" class="btn-orange w-full mt-14">💾 Sürücü Değişikliklerini Kaydet</button>
        </form>
    `;
    document.getElementById('adminEditModal').classList.remove('hidden');
}

async function submitEditDriver(e, driverId) {
    e.preventDefault();
    try {
        await LineAssistAuth.apiFetch(`/api/admin/drivers/${driverId}`, {
            method: 'PUT',
            body: JSON.stringify({
                fullName: document.getElementById('edDrvName').value,
                phoneNumber: document.getElementById('edDrvPhone').value,
                email: document.getElementById('edDrvEmail').value,
                licenseCode: document.getElementById('edDrvLic').value,
                ibanNumber: document.getElementById('edDrvIban').value,
                experienceYears: Number(document.getElementById('edDrvExp').value),
                walletBalance: Number(document.getElementById('edDrvWallet').value),
                assignedVehicleId: document.getElementById('edDrvVehicle').value,
                currentAddress: document.getElementById('edDrvAddr').value,
                isOnDuty: document.getElementById('edDrvDuty').checked,
                isAvailable: document.getElementById('edDrvAvail').checked,
                newPassword: document.getElementById('edDrvPwd').value || null
            })
        });
        closeEditModal();
        showToast('✅ Sürücü bilgileri güncellendi ve işlem loglandı.');
        await loadAdminOverview();
    } catch (err) {
        showToast('⚠️ ' + err.message);
    }
}

async function handleDeleteDriver(driverId, fullName) {
    const alsoTruck = confirm(`${fullName} adlı sürücüyü sistemden kaldırmak istediğinize emin misiniz?\n\nTamam'a basarsanız sürücü silinir.`);
    if (!alsoTruck) return;
    const removeTruckToo = confirm(`Bu sürücüye zimmetli çekici aracını da envanterden kaldırmak ister misiniz?\n(Tamam = Çekiciyi de sil, İptal = Çekici envanterde kalsın)`);
    try {
        await LineAssistAuth.apiFetch(`/api/admin/drivers/${driverId}?alsoDeleteTruck=${removeTruckToo}`, { method: 'DELETE' });
        showToast('🗑️ Sürücü kaldırıldı ve AuditLog tablosuna kaydedildi.');
        await loadAdminOverview();
    } catch (err) {
        showToast('⚠️ ' + err.message);
    }
}

/* ==================== 2. ÇEKİCİ ARAÇ ENVANTERİ (DOĞRUDAN ELLE DÜZENLEME & SİLME) ==================== */

function renderVehiclesTable(vehicles) {
    document.getElementById('adminVehiclesTable').innerHTML = `
        <table class="data-table">
            <thead>
                <tr>
                    <th>Plaka</th>
                    <th>Marka &amp; Model</th>
                    <th>Kategori</th>
                    <th>Maks Tonaj</th>
                    <th>Hidrolik Vinç</th>
                    <th>Açılış Ücreti (₺)</th>
                    <th>KM Ücreti (₺)</th>
                    <th>İşlemler</th>
                </tr>
            </thead>
            <tbody>
                ${vehicles.map(v => `
                    <tr>
                        <td><input id="vPlate-${v.id}" class="input-control" style="min-width:110px;font-weight:700;" value="${v.plateNumber}" /></td>
                        <td><input id="vModel-${v.id}" class="input-control" style="min-width:210px;" value="${v.brandModel}" /></td>
                        <td>
                            <select id="vCat-${v.id}" class="input-control" style="min-width:155px;">
                                <option value="0" ${v.category === 0 ? 'selected' : ''}>Kayar Kasa</option>
                                <option value="1" ${v.category === 1 ? 'selected' : ''}>Ağır Hizmet Vinçli</option>
                                <option value="2" ${v.category === 2 ? 'selected' : ''}>MotoRescue</option>
                            </select>
                        </td>
                        <td><input id="vTon-${v.id}" type="number" step="0.5" class="input-control" style="width:85px;" value="${v.maxTonnage}" /></td>
                        <td style="text-align:center;"><input id="vWinch-${v.id}" type="checkbox" style="width:18px;height:18px;" ${v.hasHydraulicWinch ? 'checked' : ''} /></td>
                        <td><input id="vBase-${v.id}" type="number" step="10" class="input-control" style="width:95px;" value="${v.baseOpeningFare}" /></td>
                        <td><input id="vKm-${v.id}" type="number" step="1" class="input-control" style="width:85px;" value="${v.perKilometerRate}" /></td>
                        <td style="white-space:nowrap;">
                            <button class="btn-navy" style="padding:6px 10px;font-size:0.76rem;" onclick="saveInlineVehicle('${v.id}')">💾 Kaydet</button>
                            <button class="btn-danger-outline" style="padding:6px 10px;font-size:0.76rem;" onclick="deleteVehicle('${v.id}', '${v.plateNumber}')">🗑️ Sil</button>
                        </td>
                    </tr>
                `).join('')}
            </tbody>
        </table>
    `;
}

async function handleCreateStandaloneVehicle(e) {
    e.preventDefault();
    try {
        await LineAssistAuth.apiFetch('/api/admin/vehicles', {
            method: 'POST',
            body: JSON.stringify({
                plateNumber: document.getElementById('addVehPlate').value,
                brandModel: document.getElementById('addVehModel').value,
                category: Number(document.getElementById('addVehCat').value),
                maxTonnage: Number(document.getElementById('addVehTon').value),
                hasHydraulicWinch: true,
                baseOpeningFare: Number(document.getElementById('addVehBase').value),
                perKilometerRate: Number(document.getElementById('addVehKm').value)
            })
        });
        e.target.reset();
        showToast('✅ Yeni çekici aracı envantere eklendi ve loglandı!');
        await loadAdminOverview();
    } catch (err) {
        showToast('⚠️ ' + err.message);
    }
}

async function saveInlineVehicle(vehicleId) {
    try {
        await LineAssistAuth.apiFetch(`/api/admin/vehicles/${vehicleId}`, {
            method: 'PUT',
            body: JSON.stringify({
                plateNumber: document.getElementById(`vPlate-${vehicleId}`).value,
                brandModel: document.getElementById(`vModel-${vehicleId}`).value,
                category: Number(document.getElementById(`vCat-${vehicleId}`).value),
                maxTonnage: Number(document.getElementById(`vTon-${vehicleId}`).value),
                hasHydraulicWinch: document.getElementById(`vWinch-${vehicleId}`).checked,
                baseOpeningFare: Number(document.getElementById(`vBase-${vehicleId}`).value),
                perKilometerRate: Number(document.getElementById(`vKm-${vehicleId}`).value)
            })
        });
        showToast('💾 Çekici envanter bilgileri güncellendi ve loglandı!');
        await loadAdminOverview();
    } catch (err) {
        showToast('⚠️ ' + err.message);
    }
}

async function deleteVehicle(vehicleId, plate) {
    if (!confirm(`${plate} plakalı çekici aracını envanterden kaldırmak istediğinize emin misiniz?`)) return;
    try {
        await LineAssistAuth.apiFetch(`/api/admin/vehicles/${vehicleId}`, { method: 'DELETE' });
        showToast(`🗑️ ${plate} envanterden kaldırıldı.`);
        await loadAdminOverview();
    } catch (err) {
        showToast('⚠️ ' + err.message);
    }
}

/* ==================== 3. ÇEKİCİ İSTEKLERİ (ELLE DÜZENLE & SİL) ==================== */

function renderRequestsTable(requests) {
    document.getElementById('adminRequestsTable').innerHTML = `
        <table class="data-table">
            <thead>
                <tr>
                    <th>Çağrı Kodu</th>
                    <th>Durum</th>
                    <th>Müşteri</th>
                    <th>Araç &amp; Sebep</th>
                    <th>Alış Konumu</th>
                    <th>Hedef Konum</th>
                    <th>Atanan Çekici</th>
                    <th>Tutar</th>
                    <th>İşlemler</th>
                </tr>
            </thead>
            <tbody>
                ${requests.map(r => `
                    <tr>
                        <td><strong>${r.requestCode}</strong><br/><small style="color:#64748b;">${r.createdAt}</small></td>
                        <td><span class="status-pill ${r.statusKey === 'Completed' ? 'green' : (r.statusKey === 'Cancelled' ? 'gray' : 'orange')}">${r.statusText}</span></td>
                        <td><strong>${r.customerName}</strong><br/><small>${r.customerPhone}</small></td>
                        <td><strong>${r.customerVehiclePlate}</strong> (${r.customerVehicleModel})<br/><small>${r.breakdownTypeName}</small></td>
                        <td>${r.pickupLocation.address}</td>
                        <td>${r.dropoffLocation.address} (${r.towingDistanceKm} km)</td>
                        <td>${r.driverName ? `<strong>${r.driverName}</strong><br/><small>${r.driverTruckPlate}</small>` : '<em>Bekliyor</em>'}</td>
                        <td><strong>${(r.finalPrice ?? r.estimatedPrice).toLocaleString('tr-TR')} ₺</strong></td>
                        <td style="white-space:nowrap;">
                            <button class="btn-ghost" style="padding:5px 8px;font-size:0.75rem;" onclick="openEditRequestModal('${r.id}')">✏️ Düzenle</button>
                            <button class="btn-danger-outline" style="padding:5px 8px;font-size:0.75rem;" onclick="deleteRequest('${r.id}', '${r.requestCode}')">🗑️ Sil</button>
                        </td>
                    </tr>
                `).join('')}
            </tbody>
        </table>
    `;
}

function openEditRequestModal(requestId) {
    const r = adminData.requests.find(x => x.id === requestId);
    if (!r) return;

    const statuses = [
        [0, 'Sürücü Bekleniyor'], [1, 'Sürücü Kabul Etti'], [2, 'Çekici Müşteriye Geliyor'],
        [3, 'Olay Yerinde'], [4, 'Araç Hedefe Çekiliyor'], [5, 'Teslimat Tamamlandı'], [6, 'İptal Edildi']
    ];

    document.getElementById('editModalTitle').textContent = `🚨 Çekici Talebi Düzenle: ${r.requestCode}`;
    document.getElementById('editModalBody').innerHTML = `
        <form onsubmit="submitEditRequest(event, '${r.id}')">
            <div class="grid-2">
                <div><label class="field-label">Müşteri Araç Plakası</label><input id="edReqPlate" class="input-control" value="${r.customerVehiclePlate}" required /></div>
                <div><label class="field-label">Araç Marka / Model</label><input id="edReqModel" class="input-control" value="${r.customerVehicleModel}" required /></div>
            </div>
            <div class="mt-8">
                <label class="field-label">Alış Adresi</label>
                <input id="edReqPickup" class="input-control" value="${r.pickupLocation.address}" required />
            </div>
            <div class="mt-8">
                <label class="field-label">Hedef Adres</label>
                <input id="edReqDropoff" class="input-control" value="${r.dropoffLocation.address}" required />
            </div>
            <div class="grid-2 mt-8">
                <div><label class="field-label">Tahmini Tutar (₺)</label><input id="edReqEst" type="number" class="input-control" value="${r.estimatedPrice}" required /></div>
                <div>
                    <label class="field-label">Operasyon Durumu</label>
                    <select id="edReqStatus" class="input-control">
                        ${statuses.map(([val, lbl]) => `<option value="${val}" ${r.status === val ? 'selected' : ''}>${lbl}</option>`).join('')}
                    </select>
                </div>
            </div>
            <div class="mt-8">
                <label class="field-label">Müşteri / Operasyon Notu</label>
                <input id="edReqNotes" class="input-control" value="${r.customerNotes || ''}" />
            </div>
            <button type="submit" class="btn-orange w-full mt-14">💾 Talep Değişikliklerini Kaydet</button>
        </form>
    `;
    document.getElementById('adminEditModal').classList.remove('hidden');
}

async function submitEditRequest(e, reqId) {
    e.preventDefault();
    const est = Number(document.getElementById('edReqEst').value);
    const st = Number(document.getElementById('edReqStatus').value);
    try {
        await LineAssistAuth.apiFetch(`/api/admin/requests/${reqId}`, {
            method: 'PUT',
            body: JSON.stringify({
                customerVehiclePlate: document.getElementById('edReqPlate').value,
                customerVehicleModel: document.getElementById('edReqModel').value,
                pickupAddress: document.getElementById('edReqPickup').value,
                dropoffAddress: document.getElementById('edReqDropoff').value,
                estimatedPrice: est,
                finalPrice: st === 5 ? est : null,
                status: st,
                customerNotes: document.getElementById('edReqNotes').value
            })
        });
        closeEditModal();
        showToast('✅ Çekici talebi güncellendi ve loglandı.');
        await loadAdminOverview();
    } catch (err) {
        showToast('⚠️ ' + err.message);
    }
}

async function deleteRequest(reqId, code) {
    if (!confirm(`${code} kodlu çekici talebini silmek istediğinize emin misiniz?`)) return;
    try {
        await LineAssistAuth.apiFetch(`/api/admin/requests/${reqId}`, { method: 'DELETE' });
        showToast(`🗑️ ${code} talebi silindi.`);
        await loadAdminOverview();
    } catch (err) {
        showToast('⚠️ ' + err.message);
    }
}

/* ==================== 4. MÜŞTERİLER (ELLE DÜZENLE & SİL) ==================== */

function renderCustomersTable(customers) {
    document.getElementById('adminCustomersTable').innerHTML = `
        <table class="data-table">
            <thead>
                <tr>
                    <th>Ad Soyad</th>
                    <th>Üyelik</th>
                    <th>Telefon</th>
                    <th>E-Posta</th>
                    <th>Kasko Poliçesi</th>
                    <th>Şehir</th>
                    <th>İşlemler</th>
                </tr>
            </thead>
            <tbody>
                ${customers.map(c => `
                    <tr>
                        <td><strong>${c.fullName}</strong></td>
                        <td><span class="status-pill ${c.isGuest ? 'gray' : 'green'}">${c.isGuest ? 'Misafir' : 'Üye'}</span></td>
                        <td>${c.phoneNumber}</td>
                        <td>${c.isGuest ? '<em>Misafir</em>' : c.email}</td>
                        <td>${c.hasInsuranceCoverage ? c.insurancePolicyNumber : 'Yok'}</td>
                        <td>${c.city || '-'}</td>
                        <td style="white-space:nowrap;">
                            <button class="btn-ghost" style="padding:5px 8px;font-size:0.75rem;" onclick="openEditCustomerModal('${c.id}')">✏️ Düzenle</button>
                            <button class="btn-danger-outline" style="padding:5px 8px;font-size:0.75rem;" onclick="deleteCustomer('${c.id}', '${c.fullName.replace(/'/g, '')}')">🗑️ Sil</button>
                        </td>
                    </tr>
                `).join('')}
            </tbody>
        </table>
    `;
}

function openEditCustomerModal(customerId) {
    const c = adminData.customers.find(x => x.id === customerId);
    if (!c) return;

    document.getElementById('editModalTitle').textContent = `👤 Müşteri Düzenle: ${c.fullName}`;
    document.getElementById('editModalBody').innerHTML = `
        <form onsubmit="submitEditCustomer(event, '${c.id}')">
            <div class="grid-2">
                <div><label class="field-label">Ad Soyad</label><input id="edCustName" class="input-control" value="${c.fullName}" required /></div>
                <div><label class="field-label">Telefon</label><input id="edCustPhone" class="input-control" value="${c.phoneNumber}" required /></div>
            </div>
            <div class="grid-2 mt-8">
                <div><label class="field-label">E-Posta</label><input id="edCustEmail" class="input-control" value="${c.email || ''}" ${c.isGuest ? 'disabled' : ''} /></div>
                <div><label class="field-label">Şehir</label><input id="edCustCity" class="input-control" value="${c.city || ''}" /></div>
            </div>
            <div class="grid-2 mt-8">
                <label style="display:flex;align-items:center;gap:8px;font-weight:700;font-size:0.83rem;">
                    <input id="edCustIns" type="checkbox" ${c.hasInsuranceCoverage ? 'checked' : ''} /> Kasko Poliçesi Var
                </label>
                <div><label class="field-label">Poliçe No</label><input id="edCustPol" class="input-control" value="${c.insurancePolicyNumber || ''}" /></div>
            </div>
            <button type="submit" class="btn-orange w-full mt-14">💾 Müşteri Bilgilerini Kaydet</button>
        </form>
    `;
    document.getElementById('adminEditModal').classList.remove('hidden');
}

async function submitEditCustomer(e, custId) {
    e.preventDefault();
    try {
        await LineAssistAuth.apiFetch(`/api/admin/customers/${custId}`, {
            method: 'PUT',
            body: JSON.stringify({
                fullName: document.getElementById('edCustName').value,
                phoneNumber: document.getElementById('edCustPhone').value,
                email: document.getElementById('edCustEmail').value,
                city: document.getElementById('edCustCity').value,
                hasInsuranceCoverage: document.getElementById('edCustIns').checked,
                insurancePolicyNumber: document.getElementById('edCustPol').value,
                nationalId: null
            })
        });
        closeEditModal();
        showToast('✅ Müşteri kaydı güncellendi ve loglandı.');
        await loadAdminOverview();
    } catch (err) {
        showToast('⚠️ ' + err.message);
    }
}

async function deleteCustomer(custId, name) {
    if (!confirm(`${name} adlı müşteri kaydını silmek istediğinize emin misiniz?`)) return;
    try {
        await LineAssistAuth.apiFetch(`/api/admin/customers/${custId}`, { method: 'DELETE' });
        showToast('🗑️ Müşteri kaydı kaldırıldı.');
        await loadAdminOverview();
    } catch (err) {
        showToast('⚠️ ' + err.message);
    }
}

function closeEditModal() {
    document.getElementById('adminEditModal').classList.add('hidden');
}

/* ==================== 5. SİSTEM İŞLEM VE DENETİM LOGLARI (AUDIT LOGS) ==================== */

function renderAuditLogsTable(logs) {
    const container = document.getElementById('adminAuditLogsTable');
    if (!logs || logs.length === 0) {
        container.innerHTML = `<p style="padding:14px;color:#64748b;">Henüz kayıtlı işlem logu bulunmuyor.</p>`;
        return;
    }

    const badgeColor = (act) => {
        if (act === 'CREATE') return 'green';
        if (act === 'DELETE' || act === 'SECURITY') return 'orange';
        return 'gray';
    };

    container.innerHTML = `
        <table class="data-table">
            <thead>
                <tr>
                    <th>Tarih &amp; Saat</th>
                    <th>İşlem Türü</th>
                    <th>Hedef Tablo / Varlık</th>
                    <th>İşlemi Yapan</th>
                    <th>İşlem Özeti &amp; Detay</th>
                </tr>
            </thead>
            <tbody>
                ${logs.map(l => `
                    <tr>
                        <td style="white-space:nowrap;">${l.createdAt}</td>
                        <td><span class="status-pill ${badgeColor(l.actionType)}">${l.actionType}</span></td>
                        <td><strong>${l.entityName}</strong><br/><small style="color:#64748b;">${l.entityId.substring(0, Math.min(18, l.entityId.length))}</small></td>
                        <td>${l.actorEmail}</td>
                        <td><strong>${l.summary}</strong>${l.details ? `<br/><small style="color:#64748b;">${l.details}</small>` : ''}</td>
                    </tr>
                `).join('')}
            </tbody>
        </table>
    `;
}

/* ==================== 6. ÇİFT VERİTABANI GÖRÜNTÜLEYİCİSİ (drivers.db & lineassist.db) ==================== */

function renderSelectedDbTable() {
    if (!adminData?.database) return;
    const db = adminData.database;
    document.getElementById('dbMetaInfo').textContent =
        `Sürücü Veritabanı: drivers.db (${db.driversDbSizeKb} KB)  |  Ana Veritabanı: lineassist.db (${db.mainDbSizeKb} KB)`;

    const tableName = document.getElementById('dbTablePicker').value;
    const rows = db.tables[tableName] || [];
    const container = document.getElementById('rawDbTableContainer');

    if (rows.length === 0) {
        container.innerHTML = `<p style="padding:14px;font-size:0.84rem;color:#64748b;">${tableName} tablosunda henüz kayıt yok.</p>`;
        return;
    }

    const columns = Object.keys(rows[0]);
    container.innerHTML = `
        <table class="data-table">
            <thead>
                <tr>${columns.map(col => `<th>${col}</th>`).join('')}</tr>
            </thead>
            <tbody>
                ${rows.map(row => `
                    <tr>
                        ${columns.map(col => {
                            let val = row[col];
                            if (val === null || val === undefined) return '<td style="color:#94a3b8;">NULL</td>';
                            let str = String(val);
                            if (str.length > 75) str = str.substring(0, 75) + '...';
                            return `<td>${str}</td>`;
                        }).join('')}
                    </tr>
                `).join('')}
            </tbody>
        </table>
    `;
}

function renderFleetMap(drivers, requests) {
    if (!adminMapCtrl || !adminMapCtrl.isReady) return;
    adminMapCtrl.clearOverlays();

    drivers.forEach(d => {
        adminMapCtrl.addBadgeMarker(
            d.currentLocation.latitude,
            d.currentLocation.longitude,
            !d.isOnDuty ? 'dropoff' : (d.isAvailable ? 'truck-avail' : 'truck-busy'),
            `🚛 ${d.truck.plateNumber}`,
            `<strong>${d.fullName}</strong><br/>${d.truck.brandModel}<br/>Durum: ${d.isAvailable ? 'Müsait' : 'Görevde'}`
        );
    });

    requests
        .filter(r => r.statusKey !== 'Completed' && r.statusKey !== 'Cancelled')
        .forEach(r => {
            adminMapCtrl.addBadgeMarker(
                r.pickupLocation.latitude,
                r.pickupLocation.longitude,
                'pickup',
                `🚨 ${r.requestCode}`,
                `<strong>Müşteri: ${r.customerName}</strong><br/>${r.customerVehiclePlate}<br/>${r.pickupLocation.address}`
            );
        });
}

async function handleCreateDriver(e) {
    e.preventDefault();
    const existingVehId = document.getElementById('newDrvExistingVehicle').value;
    try {
        await LineAssistAuth.apiFetch('/api/admin/drivers', {
            method: 'POST',
            body: JSON.stringify({
                fullName: document.getElementById('newDrvName').value,
                phoneNumber: document.getElementById('newDrvPhone').value,
                email: document.getElementById('newDrvEmail').value,
                password: document.getElementById('newDrvPwd').value,
                licenseCode: 'SRC-4 / E Sınıfı',
                existingVehicleId: existingVehId || null,
                truckPlate: document.getElementById('newTruckPlate').value || '34 LA 999',
                truckBrandModel: document.getElementById('newTruckModel').value || 'Standart Kurtarıcı',
                truckCategory: Number(document.getElementById('newTruckCat').value),
                maxTonnage: 4.5,
                initialLat: 41.0520,
                initialLng: 29.0100,
                initialAddress: 'İstanbul Merkez İstasyon'
            })
        });
        showToast('✅ Yeni sürücü drivers.db veritabanına eklendi ve işlem loglandı!');
        e.target.reset();
        onPickExistingVehicleForNewDriver();
        await loadAdminOverview();
    } catch (err) {
        showToast('⚠️ ' + err.message);
    }
}

async function handleSaveGoogleMapsKey(e) {
    e.preventDefault();
    const key = document.getElementById('inputMapsApiKey').value.trim();
    try {
        await LineAssistAuth.apiFetch('/api/admin/settings/maps-key', {
            method: 'POST',
            body: JSON.stringify({ apiKey: key })
        });
        showToast('✅ Google Maps API Anahtarınız kaydedildi! Harita yeniden başlatılıyor...');
        setTimeout(() => window.location.reload(), 1000);
    } catch (err) {
        showToast('⚠️ ' + err.message);
    }
}

function exportAdminReportPdf() {
    if (!adminData) return;
    const win = window.open('', '_blank', 'width=1000,height=900');
    if (!win) return;
    const k = adminData.kpis;
    const reqRows = (adminData.requests || []).map(r => `
        <tr>
            <td>${r.requestCode}</td>
            <td>${r.createdAt}</td>
            <td>${r.customerName}</td>
            <td>${r.customerVehiclePlate} (${r.customerVehicleModel})</td>
            <td>${r.driverName || '-'}</td>
            <td>${r.statusText}</td>
            <td>${(r.finalPrice ?? r.estimatedPrice).toLocaleString('tr-TR')} ₺</td>
        </tr>
    `).join('');

    win.document.write(`<!DOCTYPE html><html lang="tr"><head><meta charset="UTF-8"><title>LineAssist Yönetici Operasyon Raporu</title>
    <style>
        body { font-family: 'Segoe UI', Arial, sans-serif; padding: 30px; color: #0f172a; }
        .hdr { display: flex; justify-content: space-between; align-items: center; border-bottom: 3px solid #0a365a; padding-bottom: 14px; margin-bottom: 20px; }
        .kpis { display: grid; grid-template-columns: repeat(4, 1fr); gap: 12px; margin-bottom: 22px; }
        .kpi { border: 1px solid #cbd5e1; border-radius: 8px; padding: 12px; text-align: center; }
        table { width: 100%; border-collapse: collapse; font-size: 12px; }
        th, td { border: 1px solid #cbd5e1; padding: 8px; text-align: left; }
        th { background: #0a365a; color: #fff; }
    </style></head><body>
        <div class="hdr">
            <div><h1 style="margin:0;color:#0a365a;">LINE<span style="color:#ea580c;">ASSIST</span> — Genel Operasyon Raporu</h1>
            <small>Oluşturulma Tarihi: ${new Date().toLocaleString('tr-TR')} • Web: https://lineassist.com.tr • İletişim: info@lineassist.com.tr / 0545 660 25 59 • Sürüm: v1.1.2</small></div>
            <strong>Filo: ${k.totalFleetVehicles} Araç | Ciro: ${k.totalRevenue.toLocaleString('tr-TR')} ₺</strong>
        </div>
        <div class="kpis">
            <div class="kpi"><small>Toplam Çekici</small><br/><strong>${k.totalFleetVehicles}</strong></div>
            <div class="kpi"><small>Kayıtlı Sürücü</small><br/><strong>${k.totalDrivers}</strong></div>
            <div class="kpi"><small>Toplam Çağrı</small><br/><strong>${k.totalRequests}</strong></div>
            <div class="kpi"><small>Toplam Ciro</small><br/><strong>${k.totalRevenue.toLocaleString('tr-TR')} ₺</strong></div>
        </div>
        <table>
            <thead><tr><th>Çağrı Kodu</th><th>Tarih</th><th>Müşteri</th><th>Araç</th><th>Sürücü</th><th>Durum</th><th>Tutar</th></tr></thead>
            <tbody>${reqRows}</tbody>
        </table>
        <script>window.onload = () => { setTimeout(() => window.print(), 350); };<\/script>
    </body></html>`);
    win.document.close();
}

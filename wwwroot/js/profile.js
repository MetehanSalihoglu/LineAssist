// Kullanıcı & Çekici Sürücüsü Profil Görüntüleme ve Güncelleme Kontrolcüsü

let currentRole = null;
let currentProfile = null;

document.addEventListener('DOMContentLoaded', async () => {
    const session = LineAssistAuth.getSession();
    if (!session || !LineAssistAuth.getToken()) {
        window.location.href = '/';
        return;
    }

    await loadProfileData();
});

function getHomeUrlByRole(role) {
    if (role === 'Customer') return '/customer.html';
    if (role === 'Driver') return '/driver.html';
    if (role === 'Admin') return '/admin.html';
    return '/';
}

async function loadProfileData() {
    try {
        const data = await LineAssistAuth.apiFetch('/api/profile');
        currentRole = data.role;
        currentProfile = data.profile;
        if (data.session) LineAssistAuth.saveSession(data.session);

        const homeUrl = getHomeUrlByRole(currentRole);
        document.getElementById('brandBackLink').href = homeUrl;
        document.getElementById('btnBackToPanel').href = homeUrl;

        renderProfilePage();
    } catch (err) {
        showToast('⚠️ ' + err.message);
    }
}

function renderProfilePage() {
    const p = currentProfile;
    if (!p) return;

    // Üst bar avatar + isim
    LineAssistAuth.renderHeaderUserChip('headerAvatarBox', 'headerUserName', p.fullName, p.profilePhotoUrl);

    // Sol büyük profil fotoğrafı / baş harfler
    const avatarBox = document.getElementById('avatarPreviewBox');
    if (p.profilePhotoUrl) {
        avatarBox.innerHTML = `<img src="${p.profilePhotoUrl}?t=${Date.now()}" alt="${p.fullName}" />`;
        document.getElementById('btnRemovePhoto').classList.remove('hidden');
    } else {
        avatarBox.textContent = LineAssistAuth.getInitials(p.fullName);
        document.getElementById('btnRemovePhoto').classList.add('hidden');
    }

    document.getElementById('summaryFullName').textContent = p.fullName;
    document.getElementById('summaryRoleBadge').textContent = p.roleName || currentRole;

    // Sol özet metrikler
    const metaRows = [
        `<div class="profile-meta-row"><span>Kayıt Tarihi</span><strong>${p.createdAt || '-'}</strong></div>`,
        `<div class="profile-meta-row"><span>Telefon</span><strong>${p.phoneNumber || '-'}</strong></div>`,
        `<div class="profile-meta-row"><span>Şehir</span><strong>${p.city || 'Belirtilmedi'}</strong></div>`
    ];

    if (currentRole === 'Driver') {
        metaRows.push(`<div class="profile-meta-row"><span>Çekici Plakası</span><strong>${p.truck?.plateNumber || '-'}</strong></div>`);
        metaRows.push(`<div class="profile-meta-row"><span>Sürücü Puanı</span><strong>⭐ ${p.averageRating} (${p.totalCompletedJobs} Görev)</strong></div>`);
        metaRows.push(`<div class="profile-meta-row"><span>Cüzdan Bakiyesi</span><strong style="color:#10b981;">${(p.walletBalance || 0).toLocaleString('tr-TR')} ₺</strong></div>`);
    } else if (currentRole === 'Customer') {
        metaRows.push(`<div class="profile-meta-row"><span>Tamamlanan Hizmet</span><strong>${p.completedRidesCount || 0} Çağrı</strong></div>`);
        metaRows.push(`<div class="profile-meta-row"><span>Kasko Durumu</span><strong>${p.hasInsuranceCoverage ? p.insurancePolicyNumber : 'Standart'}</strong></div>`);
    }
    document.getElementById('summaryMetaList').innerHTML = metaRows.join('');

    // Ortak kişisel bilgi form alanları
    document.getElementById('pfFullName').value = p.fullName || '';
    document.getElementById('pfPhone').value = p.phoneNumber || '';
    document.getElementById('pfEmail').value = p.email || '';
    document.getElementById('pfNationalId').value = p.nationalId || '';
    document.getElementById('pfBirthDate').value = p.birthDate || '';
    document.getElementById('pfCity').value = p.city || '';
    document.getElementById('pfBloodGroup').value = p.bloodGroup || '';
    document.getElementById('pfAddressDetail').value = p.addressDetail || '';
    document.getElementById('pfEmergency').value = p.emergencyContact || '';
    document.getElementById('pfBio').value = p.bio || '';

    // Rol bazlı özel alanlar
    document.getElementById('customerExtraFields').classList.toggle('hidden', currentRole !== 'Customer');
    document.getElementById('customerVehiclesCard').classList.toggle('hidden', currentRole !== 'Customer');
    document.getElementById('guestUpgradeBox').classList.toggle('hidden', !(currentRole === 'Customer' && p.isGuest));
    document.getElementById('passwordChangeCard').classList.toggle('hidden', Boolean(currentRole === 'Customer' && p.isGuest));

    document.getElementById('driverExtraFields').classList.toggle('hidden', currentRole !== 'Driver');
    document.getElementById('adminExtraFields').classList.toggle('hidden', currentRole !== 'Admin');

    if (currentRole === 'Customer') {
        document.getElementById('pfHasInsurance').checked = Boolean(p.hasInsuranceCoverage);
        document.getElementById('pfPolicyNo').value = p.insurancePolicyNumber || '';
        renderCustomerVehicles(p.vehicles || []);
    } else if (currentRole === 'Driver') {
        document.getElementById('pfLicenseCode').value = p.licenseCode || '';
        document.getElementById('pfExperienceYears').value = p.experienceYears ?? 5;
        document.getElementById('pfIban').value = p.ibanNumber || '';
        document.getElementById('pfTruckPlate').value = p.truck?.plateNumber || '';
        document.getElementById('pfTruckModel').value = p.truck?.brandModel || '';
    } else if (currentRole === 'Admin') {
        document.getElementById('pfAdminTitle').value = p.title || '';
    }
}

function renderCustomerVehicles(vehicles) {
    const list = document.getElementById('myVehiclesList');
    if (!vehicles || vehicles.length === 0) {
        list.innerHTML = `<p style="font-size:0.82rem;color:#64748b;">Henüz kayıtlı aracınız bulunmuyor. Aşağıdan aracınızı ekleyebilirsiniz.</p>`;
        return;
    }

    list.innerHTML = vehicles.map(v => `
        <div class="vehicle-item-row">
            <div>
                <strong style="color:#0a365a;">${v.plateNumber} — ${v.brandAndModel}</strong>
                <div style="font-size:0.76rem;color:#64748b;">${v.vehicleTypeName} • Renk: ${v.color}</div>
            </div>
            <button type="button" class="btn-danger-outline" onclick="handleDeleteVehicle('${v.id}')">Sil</button>
        </div>
    `).join('');
}

async function handleSaveProfile(e) {
    e.preventDefault();
    try {
        const payload = {
            fullName: document.getElementById('pfFullName').value,
            phoneNumber: document.getElementById('pfPhone').value,
            email: document.getElementById('pfEmail').value,
            nationalId: document.getElementById('pfNationalId').value,
            birthDate: document.getElementById('pfBirthDate').value,
            city: document.getElementById('pfCity').value,
            bloodGroup: document.getElementById('pfBloodGroup').value,
            addressDetail: document.getElementById('pfAddressDetail').value,
            emergencyContact: document.getElementById('pfEmergency').value,
            bio: document.getElementById('pfBio').value,
            hasInsuranceCoverage: document.getElementById('pfHasInsurance')?.checked || false,
            insurancePolicyNumber: document.getElementById('pfPolicyNo')?.value || null,
            newPassword: document.getElementById('pfGuestUpgradePwd')?.value || null,
            licenseCode: document.getElementById('pfLicenseCode')?.value || null,
            experienceYears: Number(document.getElementById('pfExperienceYears')?.value || 5),
            ibanNumber: document.getElementById('pfIban')?.value || null,
            truckPlate: document.getElementById('pfTruckPlate')?.value || null,
            truckBrandModel: document.getElementById('pfTruckModel')?.value || null,
            adminTitle: document.getElementById('pfAdminTitle')?.value || null
        };

        const res = await LineAssistAuth.apiFetch('/api/profile', {
            method: 'PUT',
            body: JSON.stringify(payload)
        });

        if (res.session) LineAssistAuth.saveSession(res.session);
        currentProfile = res.profile;
        renderProfilePage();
        showToast('✅ Kişisel bilgileriniz başarıyla güncellendi!');
    } catch (err) {
        showToast('⚠️ ' + err.message);
    }
}

async function handlePhotoSelected(e) {
    const file = e.target.files?.[0];
    if (!file) return;

    const formData = new FormData();
    formData.append('file', file);

    try {
        const resp = await fetch('/api/profile/photo', {
            method: 'POST',
            headers: { 'X-LineAssist-Token': LineAssistAuth.getToken() || '' },
            body: formData
        });
        const data = await resp.json();
        if (!resp.ok) throw new Error(data.error || 'Fotoğraf yüklenemedi.');

        if (data.session) LineAssistAuth.saveSession(data.session);
        currentProfile = data.profile;
        renderProfilePage();
        showToast('📷 Profil fotoğrafınız güncellendi!');
    } catch (err) {
        showToast('⚠️ ' + err.message);
    } finally {
        e.target.value = '';
    }
}

async function handleRemovePhoto() {
    try {
        const data = await LineAssistAuth.apiFetch('/api/profile/photo', { method: 'DELETE' });
        if (data.session) LineAssistAuth.saveSession(data.session);
        currentProfile = data.profile;
        renderProfilePage();
        showToast('Profil fotoğrafı kaldırıldı.');
    } catch (err) {
        showToast('⚠️ ' + err.message);
    }
}

async function handleAddVehicle(e) {
    e.preventDefault();
    try {
        const updatedCustomer = await LineAssistAuth.apiFetch('/api/profile/vehicles', {
            method: 'POST',
            body: JSON.stringify({
                plateNumber: document.getElementById('newVehPlate').value,
                brandAndModel: document.getElementById('newVehModel').value,
                color: document.getElementById('newVehColor').value,
                vehicleType: Number(document.getElementById('newVehType').value)
            })
        });
        currentProfile = updatedCustomer;
        e.target.reset();
        renderProfilePage();
        showToast('🚗 Yeni aracınız profilinize eklendi!');
    } catch (err) {
        showToast('⚠️ ' + err.message);
    }
}

async function handleDeleteVehicle(vehId) {
    try {
        const updatedCustomer = await LineAssistAuth.apiFetch(`/api/profile/vehicles/${vehId}`, { method: 'DELETE' });
        currentProfile = updatedCustomer;
        renderProfilePage();
        showToast('Araç kaydı silindi.');
    } catch (err) {
        showToast('⚠️ ' + err.message);
    }
}

async function handleChangePassword(e) {
    e.preventDefault();
    try {
        await LineAssistAuth.apiFetch('/api/profile/password', {
            method: 'POST',
            body: JSON.stringify({
                currentPassword: document.getElementById('pwdCurrent').value,
                newPassword: document.getElementById('pwdNew').value
            })
        });
        e.target.reset();
        showToast('🔒 Giriş şifreniz başarıyla değiştirildi!');
    } catch (err) {
        showToast('⚠️ ' + err.message);
    }
}

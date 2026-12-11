/*
 * How the desktop app is packed (on the Windows build machine of GitHub, see .github/workflows/apps.yml):
 *   kasib-setup.exe   the installer for a direct download (per user, a shortcut on the desktop and in the Start menu)
 *   kasib.msi         the same for companies that install with MSI
 *   kasib-store.appx  the package for the Microsoft Store. Its identity comes from Partner Center
 *                     (Product management > Product identity), given to the build as KASIB_MS_* variables.
 */
const version = process.env.KASIB_VERSION_NAME || require('./package.json').version;

module.exports = {
    appId: 'af.kasib.desktop',
    productName: 'Kasib',
    copyright: 'Fida Technologies',
    buildVersion: version,
    directories: { output: 'dist', buildResources: 'build' },
    files: ['main.js', 'offline.html', 'assets/**'],
    extraMetadata: { version },
    win: {
        icon: 'build/icon.ico',
        target: [
            { target: 'nsis', arch: ['x64'] },
            { target: 'msi', arch: ['x64'] },
            { target: 'appx', arch: ['x64'] },
        ],
    },
    nsis: {
        artifactName: 'kasib-setup.${ext}',
        oneClick: false,
        perMachine: false,
        allowToChangeInstallationDirectory: true,
        createDesktopShortcut: true,
        createStartMenuShortcut: true,
        shortcutName: 'Kasib',
        installerIcon: 'build/icon.ico',
        uninstallerIcon: 'build/icon.ico',
    },
    msi: {
        artifactName: 'kasib.${ext}',
        oneClick: false,
        perMachine: false,
        createDesktopShortcut: true,
        createStartMenuShortcut: true,
        shortcutName: 'Kasib',
    },
    appx: {
        artifactName: 'kasib-store.${ext}',
        identityName: process.env.KASIB_MS_IDENTITY_NAME || 'FidaTechnologies.Kasib',
        publisher: process.env.KASIB_MS_PUBLISHER || 'CN=Fida Technologies',
        publisherDisplayName: process.env.KASIB_MS_PUBLISHER_NAME || 'Fida Technologies',
        displayName: 'Kasib',
        applicationId: 'Kasib',
        backgroundColor: '#0F4C3A',
        languages: ['fa-AF', 'ps-AF', 'en-US'],
        showNameOnTiles: false,
    },
};

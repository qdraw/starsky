import { envName, envFolder } from '../../support/commands'
import configFile from './config.json'
import { checkIfExistAndCreate } from '../helpers/create-directory-helper.cy'
const config = configFile[envFolder][envName]

// Files bigger than 50 MiB are sent in chunks of 50 MiB (ChunkSizeBytes in post-chunked-file.ts)
const ChunkSizeBytes = 50 * 1024 * 1024
// Just over the threshold: exactly 2 chunks, the last one is small
const FileSizeBytes = ChunkSizeBytes + 1024 * 1024

const sourceFixture = '20200822_111408.jpg'
const fileNameHappy = 'chunked-happy.jpg'
const fileNameRetry = 'chunked-retry.jpg'
const fileNameRestart = 'chunked-restart.jpg'
const allFileNames = [fileNameHappy, fileNameRetry, fileNameRestart]

function deleteTestFiles () {
  // API-based cleanup: does not depend on what the UI selected
  cy.request({
    failOnStatusCode: false,
    method: 'DELETE',
    url: '/starsky/api/delete',
    qs: { f: allFileNames.map((name) => `${config.mkdirPath}/${name}`).join(';') }
  })
}

/**
 * Select a jpeg that is padded with zeros up to FileSizeBytes, so no big fixture is needed.
 * The padding after the jpeg data does not change how the server treats the file.
 */
function selectBigFile (fileName: string) {
  cy.visit(config.url)
  cy.get('.item.item--more').click()
  cy.get('.menu-option--input label')

  const fileInput = '.menu-option--input input[type=file]'
  cy.get(fileInput).then((subject) => {
    cy.fixture(sourceFixture, 'binary').then((binary: string) => {
      const jpegBytes = Uint8Array.from(binary, (char) => char.codePointAt(0) ?? 0)
      const padding = new Uint8Array(FileSizeBytes - jpegBytes.length)
      const file = new File([jpegBytes, padding], fileName, { type: 'image/jpeg' })

      const dataTransfer = new DataTransfer()
      dataTransfer.items.add(file)
      const element = subject[0] as HTMLInputElement
      element.files = dataTransfer.files
      cy.get(fileInput).trigger('change', { force: true })
    })
  })
}

/**
 * Poll the API until the file is there with the exact size
 */
function waitUntilFileHasSize (fileName: string, index = 0, max = 20) {
  const filePath = `${config.mkdirPath}/${fileName}`
  cy.request({
    failOnStatusCode: false,
    url: '/starsky/api/index',
    qs: { f: filePath }
  }).then((response) => {
    if (response.body?.fileIndexItem?.size === FileSizeBytes) return
    if (index + 1 >= max) {
      expect(response.body?.fileIndexItem?.size, `size of ${filePath}`).to.equal(FileSizeBytes)
      return
    }
    cy.wait(1500)
    waitUntilFileHasSize(fileName, index + 1, max)
  })
}

function expectUploadListContains (fileName: string) {
  cy.get('[data-test=upload-files] li', { timeout: 60000 }).should(($lis) => {
    expect($lis).to.have.length(1)
    expect($lis.eq(0)).to.contain(fileName)
    // an error is shown as a status after the name, e.g. ServerError
    expect($lis.eq(0)).not.to.contain('ServerError')
  })
}

describe('Upload in chunks (11)', () => {
  beforeEach('Check some config settings and do them before each test (11)', () => {
    if (!config.isEnabled) {
      return false
    }

    cy.resetStorage()
    cy.sendAuthenticationHeader()
  })

  it('Check if folder is there & create (11)', () => {
    if (!config.isEnabled) return

    checkIfExistAndCreate(config)
    deleteTestFiles()
  })

  it('Big file is uploaded in two chunks with the exact size (11)', {
    retries: { runMode: 1, openMode: 1 }
  }, () => {
    if (!config.isEnabled) return

    // intercepts before the action that triggers the request
    cy.intercept('POST', '**/api/upload/chunk', (request) => {
      request.continue()
    }).as('chunk')
    cy.intercept('POST', '**/api/upload', cy.spy().as('singleUpload'))

    selectBigFile(fileNameHappy)

    cy.wait('@chunk').its('request.headers').should('include', { 'chunk-index': '0', 'chunk-total': '2' })
    cy.wait('@chunk').then((interception) => {
      expect(interception.request.headers['chunk-index']).to.equal('1')
      expect(interception.response?.statusCode).to.equal(200)
    })
    cy.get('@singleUpload').should('not.have.been.called')

    expectUploadListContains(fileNameHappy)
    waitUntilFileHasSize(fileNameHappy)
    cy.get('.modal-exit-button').click()
  })

  it('A dropped connection on a chunk is retried (11)', {
    retries: { runMode: 1, openMode: 1 }
  }, () => {
    if (!config.isEnabled) return

    let dropped = false
    cy.intercept('POST', '**/api/upload/chunk', (request) => {
      if (request.headers['chunk-index'] === '1' && !dropped) {
        dropped = true
        request.destroy()
        return
      }
      request.continue()
    }).as('chunk')

    selectBigFile(fileNameRetry)

    expectUploadListContains(fileNameRetry)
    waitUntilFileHasSize(fileNameRetry)
    cy.then(() => {
      expect(dropped, 'the first attempt of chunk 1 was dropped').to.equal(true)
    })
    cy.get('.modal-exit-button').click()
  })

  it('A wrong checksum gives 422 and the upload restarts (11)', {
    retries: { runMode: 1, openMode: 1 }
  }, () => {
    if (!config.isEnabled) return

    // same result for the client as bytes that changed in transit: the merged file does not match
    let spoiled = false
    const chunkStatuses: string[] = []
    cy.intercept('POST', '**/api/upload/chunk', (request) => {
      if (request.headers['chunk-index'] === '1' && !spoiled) {
        spoiled = true
        request.headers['file-sha256'] = '0'.repeat(64)
      }
      request.continue((response) => {
        chunkStatuses.push(`${request.headers['chunk-index']}:${response.statusCode}`)
      })
    }).as('chunk')

    selectBigFile(fileNameRestart)

    expectUploadListContains(fileNameRestart)
    waitUntilFileHasSize(fileNameRestart)
    cy.then(() => {
      // first run fails on the last chunk, the second run (new upload id) sends everything again
      expect(chunkStatuses).to.deep.equal(['0:202', '1:422', '0:202', '1:200'])
    })
    cy.get('.modal-exit-button').click()
  })

  it('Clean up the uploaded files (11)', () => {
    if (!config.isEnabled) return

    deleteTestFiles()
  })
})

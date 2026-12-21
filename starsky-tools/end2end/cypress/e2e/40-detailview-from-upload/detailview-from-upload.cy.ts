import { envName, envFolder } from '../../support/commands'
import configFile from './config.json'
import { ensureFolderWithImages } from '../helpers/create-directory-helper.cy'
import flow from './flow.json'
const config = configFile[envFolder][envName]

describe('DetailView (from upload) (40)', () => {
  beforeEach('Check some config settings and do them before each test', () => {
    // Check if test is enabled for current environment
    if (!config.isEnabled) {
      return false
    }

    // Reset storage before every new test
    cy.resetStorage()

    cy.sendAuthenticationHeader()

    // check if folder /starsky-end2end-test and its images are here, create them if not
    ensureFolderWithImages(config)
  })

  const fileName2 = '20200822_111408.jpg'
  const fileName1 = '20200822_112430.jpg'
  const fileName3 = '20200822_134151.jpg'

  it('Check if folder is there and if files are in folder (40)', () => {
    if (!config.isEnabled) return
    cy.visit(config.url)
    cy.get(flow.content)
    // other suites can leave folders or videos in this folder, so only look at the images
    cy.get('.folder > div[data-filepath$=".jpg"]').should(($lis) => {
      expect($lis).to.have.length(3)
      expect($lis.eq(0)).to.contain(fileName2)
      expect($lis.eq(1)).to.contain(fileName1)
      expect($lis.eq(2)).to.contain(fileName3)
    })
  })

  it('Click on first item (40)', () => {
    if (!config.isEnabled) return
    cy.visit(config.url)
    cy.get(flow.boxContent).first().click()
      .url()
      .should('contain', fileName2)
  })

  it('Click on close (40)', () => {
    if (!config.isEnabled) return
    cy.visit(config.url + '/' + fileName2)
    cy.get('.item.item--first.item--close').click()
    cy.get(flow.content)
  })

  it('go next to filename3 (40)', {
    retries: { runMode: 3, openMode: 3 }
  }, () => {
    if (!config.isEnabled) return

    cy.intercept('/starsky/api/index?f=/starsky-end2end-test/20200822_112430.jpg').as('index1')
    cy.intercept('/starsky/api/index?f=/starsky-end2end-test/20200822_134151.jpg').as('index3')

    cy.visit(config.url + '/' + fileName2)

    cy.get('.nextprev.nextprev--next').first()
      .click()

    cy.wait('@index1')

    cy.url()
      .should('contain', fileName1)

    cy.wait(100)

    cy.get('.nextprev.nextprev--next').first().click()

    cy.wait('@index3')

    cy.url()
      .should('contain', fileName3)
  })

  it('go back to fileName2 (40)', {
    retries: { runMode: 3, openMode: 3 }
  }, () => {
    if (!config.isEnabled) return

    cy.clearLocalStorage()
    cy.visit(`${config.url}/${fileName3}`)

    cy.intercept('/starsky/api/index?f=/starsky-end2end-test/20200822_112430.jpg').as('index1')

    cy.get('.nextprev.nextprev--prev').first().click()
      .url()
      .should('contain', fileName1)

    cy.wait('@index1')
    cy.wait(100)

    cy.get('.nextprev.nextprev--prev').first().click()
      .url()
      .should('contain', fileName2)
  })

  it('update label data (40)', () => {
    if (!config.isEnabled) return
    cy.visit(config.url + '/' + fileName1)

    cy.get('.item.item--labels').click()

    // sourceTags is secretly updated during the run
    let sourceTags = ''

    const tagFileSelector = "[data-name='tags']"
    const appendText = ', test'

    cy.get(tagFileSelector).then(elems => {
      sourceTags = elems.text()
      cy.log(sourceTags)
    }).then(() => {
      cy.intercept('POST', '**/api/update').as('appendUpdate')
      cy.get(tagFileSelector).type(appendText)
      cy.get(tagFileSelector).blur()
      // reloading before the write finished races with the backend
      cy.wait('@appendUpdate')
    }).then(() => {
      sessionStorage.clear()
      cy.reload()
    }).then(() => {
      cy.get(tagFileSelector).should('contain', 'test')
      // sourceTags does now contain test? #wtf
      cy.get(tagFileSelector).should('contain', sourceTags)
    }).then(() => {
      // and now we going back to the orginal state
      cy.get(tagFileSelector).focus()
      cy.get(tagFileSelector).type('{selectall}').type(
        sourceTags.length > 0 ? sourceTags : '{del}',
        { parseSpecialCharSequences: false }
      )
      // intercept AFTER typing so keystrokes don't satisfy the alias early
      cy.intercept('POST', '**/api/update').as('cleanupUpdate')
      cy.get(tagFileSelector).blur()
      cy.wait('@cleanupUpdate')
    }).then(() => {
      // verify the live DOM reflects the cleanup before reloading
      cy.get(tagFileSelector).should('not.contain', 'test')
      // keystrokes can trigger their own updates that finish out of order, so wait until
      // the backend itself no longer has the test tag before verifying after a reload
      waitUntilTagsClean(`/starsky-end2end-test/${fileName1}`)
    }).then(() => {
      sessionStorage.clear()
      cy.reload()
    }).then(() => {
      cy.get(tagFileSelector).should('not.contain', 'test')
    })
  })

  function waitUntilTagsClean (filePath: string, attemptsLeft = 20): void {
    cy.request({
      url: `/api/index/?f=${filePath}&collections=false`,
      failOnStatusCode: false
    }).then((res) => {
      const tags: string = res.body?.fileIndexItem?.tags ?? ''
      if (!tags.includes('test')) return
      expect(attemptsLeft, 'backend tags no longer contain test').to.be.greaterThan(0)
      cy.wait(500)
      waitUntilTagsClean(filePath, attemptsLeft - 1)
    })
  }
})

/**
 * move-to-trash only queues the work, so right after it the items are not in the trash yet and
 * the delete answers OperationNotSupported. Poll instead of waiting a fixed time.
 */
function deleteUntilTrashed (filePaths: string, index = 0, max = 10): void {
  cy.request({
    failOnStatusCode: false,
    method: 'DELETE',
    url: '/starsky/api/delete',
    qs: { f: filePaths }
  }).then((response) => {
    const items: Array<{ status: string }> = Array.isArray(response.body) ? response.body : []
    const notTrashedYet = items.some((item) => item.status === 'OperationNotSupported')
    if (!notTrashedYet || index + 1 >= max) return
    cy.wait(1000)
    deleteUntilTrashed(filePaths, index + 1, max)
  })
}

/**
 * Remove test files for good. `DELETE /api/delete` only removes items that are in the trash
 * (tagged !delete!) and silently skips the rest, so a plain delete leaves the files behind.
 * First move them to the trash. With the system trash on, move-to-trash does not tag the items,
 * so switch it off for a moment and put the setting back afterwards (same approach as suite 50).
 * API-based: does not depend on what the UI selected, and files left by an earlier run are removed.
 *
 * @param config needs `apiEnvEndpoint`
 * @param filePaths every location the files can be in, missing ones are ignored
 */
export function deleteTestFiles (config: { apiEnvEndpoint: string }, filePaths: string[]): void {
  const joined = filePaths.join(';')
  let useSystemTrashBefore: boolean | undefined

  cy.request({ url: config.apiEnvEndpoint, method: 'GET' }).then((response) => {
    useSystemTrashBefore = response.body.useSystemTrash
    cy.request({ url: config.apiEnvEndpoint, method: 'POST', form: true, body: { useSystemTrash: false } })
  })

  cy.request({
    failOnStatusCode: false,
    method: 'POST',
    url: '/starsky/api/trash/move-to-trash',
    form: true,
    body: { f: joined }
  })
  deleteUntilTrashed(joined)

  cy.then(() => {
    if (useSystemTrashBefore === undefined) return
    cy.request({ url: config.apiEnvEndpoint, method: 'POST', form: true, body: { useSystemTrash: useSystemTrashBefore } })
  })
}

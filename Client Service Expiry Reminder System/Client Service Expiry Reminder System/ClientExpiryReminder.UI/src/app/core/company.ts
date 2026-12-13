/**
 * The company running this app. Shown in the sidebar, the page footer and on the client's own page.
 * The emails use the same details from the API's "Company" settings (appsettings.json).
 */
export const COMPANY = {
  name: 'ALEP Environmental Services',
  gstin: '24AAPFK6669L1ZJ',
  addressLines: ['1316, Fortune Business Hub, Nr. Science City Road, Sola,', 'Ahmedabad – 380060 Gujarat, India.'],
  logo: '/company-logo.svg',
} as const;

/** The address on one line, e.g. for the footer. */
export const COMPANY_ADDRESS = COMPANY.addressLines.join(' ').replace(/,\s*,/g, ',');

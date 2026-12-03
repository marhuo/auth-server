import { createOrganization } from '#lib/api/organizationApi.ts';
import { FormModelBase } from '#lib/models/FormModelBase.svelte.ts';

export class OrganizationCreateModel extends FormModelBase {
	name = $state('');

	submit = () =>
		this.run(
			{
				name: this.name
			},
			createOrganization
		);
}

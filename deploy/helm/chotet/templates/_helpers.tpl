{{- define "chotet.labels" -}}
app.kubernetes.io/part-of: chotet
app.kubernetes.io/instance: {{ .Release.Name }}
helm.sh/chart: {{ .Chart.Name }}-{{ .Chart.Version }}
{{- end }}

{{- define "chotet.image" -}}
{{- $root := index . 0 -}}{{- $image := index . 1 -}}
{{- if contains ":" $image }}{{ $image }}{{ else }}{{ $root.Values.imageRegistry }}{{ $image }}:{{ $root.Values.imageTag }}{{ end -}}
{{- end }}

{{- define "chotet.pullSecrets" -}}
{{- with .Values.imagePullSecrets }}
imagePullSecrets:
{{- range . }}
  - name: {{ . }}
{{- end }}
{{- end }}
{{- end }}

{{/* Pod hardening shared by every workload (images run as non-root) */}}
{{- define "chotet.containerSecurity" -}}
securityContext:
  allowPrivilegeEscalation: false
  capabilities: { drop: ["ALL"] }
{{- end }}
